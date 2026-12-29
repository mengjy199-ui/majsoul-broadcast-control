using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.Tests.V27;

public sealed class SanmaScoreTests
{
    [Theory]
    [InlineData(OverlayLayoutStyle.FrierenSanma, true, "frieren", 2)]
    [InlineData(OverlayLayoutStyle.FrierenVerticalAvatar, true, "frieren", 0)]
    [InlineData(OverlayLayoutStyle.VerticalAvatar, false, "mint", 0)]
    [InlineData(OverlayLayoutStyle.VerticalMatch, false, "mint", 1)]
    [InlineData(OverlayLayoutStyle.TeamMode, false, "mint", 2)]
    public void LegacyCardsMigrateOnceAndSelectScoringByTable(OverlayLayoutStyle style, bool delta, string frame, int names)
    {
        var settings = new V27Settings { OverlayStyle = style };
        settings.MigrateCards();
        Assert.Equal(delta, settings.UseDeltaCards);
        Assert.Equal(frame, settings.EventFrame);
        Assert.Equal(names, settings.CardNames);
        Assert.Equal(OverlayLayoutStyle.FrierenSanma, settings.CardStyle(3));
        Assert.Equal(delta ? OverlayLayoutStyle.FrierenVerticalAvatar : OverlayLayoutStyle.VerticalMatch, settings.CardStyle(4));
        settings.EventFrame = "assets/custom.png";
        settings = V27SettingsJson.Deserialize(V27SettingsJson.Serialize(settings));
        settings.MigrateCards();
        Assert.Equal("assets/custom.png", settings.EventFrame);
    }

    [Fact]
    public void SixiangSettingsRoundTripWithLegacySelectionsAndPriorTotals()
    {
        var settings = new V27Settings { OverlayStyle = OverlayLayoutStyle.SixiangCards,
            SixiangPrimary = SixiangNumber.TotalDelta, SixiangSecondary = SixiangNumber.Hidden, UseDeltaCards = true };
        settings.Players[0].TotalPoints = 12.5m;
        settings.SixiangPointAdjustments["contest"] = new() { [101] = 42.5m };
        var restored = V27SettingsJson.Deserialize(V27SettingsJson.Serialize(settings));
        Assert.Equal(OverlayLayoutStyle.SixiangCards, restored.OverlayStyle);
        Assert.Equal(SixiangNumber.TotalDelta, restored.SixiangPrimary);
        Assert.Equal(SixiangNumber.Hidden, restored.SixiangSecondary);
        Assert.Equal(42.5m, restored.SixiangPointAdjustments["contest"][101]);
        Assert.Equal(12.5m, restored.Players[0].TotalPoints);
        Assert.True(restored.UseDeltaCards);
        Assert.Equal(SixiangNumber.GamePoints, new V27Settings().SixiangPrimary);
        Assert.Equal(SixiangNumber.TotalPoints, new V27Settings().SixiangSecondary);
    }

    [Fact]
    public void SixiangCardsUseConfirmedPriorWithoutChangingOrdinaryTotals()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var book = new SixiangPointBook(Path.Combine(directory.FullName, "sixiang-points.json"));
            var settings = new V27Settings { OverlayStyle = OverlayLayoutStyle.SixiangCards };
            long[] accounts = [101, 102, 103, 104];
            Assert.True(book.Record(settings.OverlayStyle, "contest", Game("previous", accounts, [30000, 27000, 24000, 19000])));
            settings.Players[3].TotalPoints = 200m;
            var reducer = new LiveStateReducer(settings);
            Assert.True(reducer.Apply(new BroadcastApiState { Observe = Game("live", accounts, [25000, 25000, 25000, 25000], ended: false) }, bindPlayerAccounts: true));
            var display = reducer.Current;
            var previous = book.GetPrior(display, "contest", settings);
            Assert.Equal(-21m, previous[104]);
            SixiangPointBook.SetManualPrior(settings, "contest", 104, 22m, book.RecordedPrior("contest", 104, "live"));
            settings = V27SettingsJson.Deserialize(V27SettingsJson.Serialize(settings));
            var prior = book.GetPrior(display, "contest", settings);
            Assert.Equal(22m, prior[104]);
            Assert.Equal(200m, settings.Players[3].TotalPoints);
            var cards = ProjectCards(display, settings, prior);
            Assert.Equal(-15m, cards.Players[3].SixiangGamePoints);
            Assert.Equal(7m, cards.Players[3].SixiangTotalPoints);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void SixiangCardsExcludeTheCurrentFinalFromThePrior()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "sixiang-points.json");
            var book = new SixiangPointBook(path);
            long[] accounts = [104, 101, 102, 103];
            int[] scores = [40000, 30000, 20000, 10000];
            var final = Game("final", accounts, scores);
            Assert.False(book.Record(OverlayLayoutStyle.VerticalMatch, "contest", final));
            Assert.False(File.Exists(path));
            Assert.True(book.Record(OverlayLayoutStyle.SixiangCards, "contest", final));
            book = new SixiangPointBook(path);
            Assert.False(book.Record(OverlayLayoutStyle.SixiangCards, "contest", final));

            var settings = new V27Settings { OverlayStyle = OverlayLayoutStyle.SixiangCards, LastSettlementGameUuid = "final" };
            settings.Players[0].TotalPoints = 900m;
            var reducer = new LiveStateReducer(settings);
            Assert.True(reducer.Apply(new BroadcastApiState { Observe = final }, bindPlayerAccounts: true));
            var priorAtFinal = book.GetPrior(reducer.Current, "contest", settings);
            Assert.Equal(0m, priorAtFinal[104]);
            var expectedFinal = FourPlayerPoints.CalculatePoints(scores)[0];
            Assert.Equal(expectedFinal, ProjectCards(reducer.Current, settings, priorAtFinal).Players[0].SixiangTotalPoints);

            settings.OverlayStyle = OverlayLayoutStyle.SixiangCards;
            Assert.True(reducer.Apply(new BroadcastApiState
            {
                Observe = Game("next", [101, 102, 103, 104], [25000, 25000, 25000, 25000], ended: false)
            }, bindPlayerAccounts: true));
            Assert.Equal(expectedFinal, book.GetPrior(reducer.Current, "contest", settings)[104]);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void SixiangLedgerRecordsOfficialFinalOnceAndCarriesPointsAcrossSeats()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "points.json");
            var ledger = new ScoreDeltaLedger(path, 4, calculationPoints: true);
            int[] scores = [35300, 30000, 20000, 14700];
            var first = Game("first", [101, 102, 103, 104], scores);
            Assert.False(ledger.Record("contest", Game("live", [101, 102, 103, 104], scores, ended: false)));
            Assert.True(ledger.Record("contest", first));
            ledger = new ScoreDeltaLedger(path, 4, calculationPoints: true);
            Assert.False(ledger.Record("contest", first));
            var points = FourPlayerPoints.CalculatePoints(scores);
            Assert.Equal(points[0], ledger.Total("contest", 101, "next"));
            Assert.Equal(0, ledger.Total("contest", 101, "first"));
            var next = Game("next", [102, 103, 104, 101], scores);
            Assert.True(ledger.Record("contest", next));
            Assert.Equal(points[0] + points[3], ledger.Total("contest", 101, null));
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void FinalDeltasFollowAccountsAcrossSeatChangesWithoutRecounting()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "totals.json");
            var ledger = new ScoreDeltaLedger(path, 3);
            var first = Game("first", [101, 102, 103], [30000, 41200, 33800]);
            Assert.True(ledger.Record("contest-a", first));
            Assert.False(ledger.Record("contest-a", first));
            Assert.Equal(-5m, ledger.Total("contest-a", 101, null));
            Assert.Equal(0m, ledger.Total("contest-a", 101, "first"));

            var reopened = new ScoreDeltaLedger(path, 3);
            Assert.False(reopened.Record("contest-a", first));
            Assert.Equal(2.3m, reopened.CurrentGamePoints(37300));
            Assert.Equal(-5m, reopened.CurrentGamePoints(30000));
            Assert.Equal(-5m, reopened.Total("contest-a", 101, null));

            var second = Game("second", [102, 103, 101], [34700, 33000, 37300]);
            Assert.True(reopened.Record("contest-a", second));
            Assert.Equal(-5m, reopened.Total("contest-a", 101, "second"));
            Assert.False(reopened.Record("contest-a", second));
            Assert.Equal(-2.7m, reopened.Total("contest-a", 101, null));
            Assert.Equal(0m, reopened.Total("contest-b", 101, null));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void InvalidOrUnfinishedGameDoesNotEnterLedger()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "totals.json");
            var ledger = new ScoreDeltaLedger(path, 3);
            Assert.False(ledger.Record("contest", Game("playing", [101, 102, 103], [30000, 40000, 35000], ended: false)));
            Assert.False(ledger.Record("contest", Game("incomplete", [101, 102, 103], [30000, 40000, 34000])));
            Assert.False(ledger.Record("contest", Game("missing-id", [101, 102, 0], [30000, 40000, 35000])));
            Assert.False(File.Exists(path));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void ManualPriorTotalSurvivesReloadAndAddsEachGameOnlyOnce()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "totals.json");
            var ledger = new ScoreDeltaLedger(path, 3);
            var settings = new V27Settings();
            Assert.True(ledger.Record("contest", Game("first", [101, 102, 103], [33000, 37000, 35000])));
            var recorded = ledger.Total("contest", 101, "second");
            settings.SetScoreDeltaPriorAdjustment(3, "contest", 101, 12m - recorded);
            settings = V27SettingsJson.Deserialize(V27SettingsJson.Serialize(settings));

            decimal Displayed(string game, int score) => ledger.ProjectedTotal(
                ledger.Total("contest", 101, game) + settings.ScoreDeltaPriorAdjustment(3, "contest", 101), score);

            Assert.Equal(7m, Displayed("second", 30000));
            Assert.Equal(9m, Displayed("second", 32000));
            var second = Game("second", [103, 101, 102], [38000, 32000, 35000]);
            Assert.True(ledger.Record("contest", second));
            Assert.False(ledger.Record("contest", second));
            Assert.Equal(9m, Displayed("second", 32000));
            Assert.Equal(9m, Displayed("third", 35000));
            Assert.Equal(0m, settings.ScoreDeltaPriorAdjustment(3, "other-contest", 101));
            Assert.Equal(0m, settings.ScoreDeltaPriorAdjustment(3, "contest", 102));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void FourPlayerDeltaUses25000AndKeepsPriorTotalsAcrossSeatChangesAndReload()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "frieren-four-totals.json");
            var ledger = new ScoreDeltaLedger(path, 4);
            var settings = new V27Settings { FrierenFourShowCumulative = true };
            var first = Game("first", [101, 102, 103, 104], [28000, 22000, 25000, 25000]);
            Assert.False(ledger.Record("contest", Game("sanma", [101, 102, 103], [35000, 35000, 35000])));
            Assert.False(ledger.Record("contest", Game("incomplete", [101, 102, 103, 104], [25000, 25000, 25000, 24900])));
            Assert.True(ledger.Record("contest", first));
            settings.SetScoreDeltaPriorAdjustment(4, "contest", 101, 12m - ledger.Total("contest", 101, "second"));
            settings.SetScoreDeltaPriorAdjustment(3, "contest", 101, -6m);
            settings = V27SettingsJson.Deserialize(V27SettingsJson.Serialize(settings));

            decimal Displayed(string game, int score) => ledger.ProjectedTotal(
                ledger.Total("contest", 101, game) + settings.ScoreDeltaPriorAdjustment(4, "contest", 101), score);

            Assert.True(settings.FrierenFourShowCumulative);
            Assert.Equal(-6m, settings.ScoreDeltaPriorAdjustment(3, "contest", 101));
            Assert.Equal(7m, Displayed("second", 20000));
            Assert.Equal(9.4m, Displayed("second", 22400));
            var second = Game("second", [104, 103, 101, 102], [25000, 30000, 20000, 25000]);
            Assert.True(ledger.Record("contest", second));
            ledger = new ScoreDeltaLedger(path, 4);
            Assert.False(ledger.Record("contest", second));
            Assert.Equal(7m, Displayed("second", 20000));
            Assert.Equal(7m, Displayed("third", 25000));
            Assert.Equal(0m, ledger.Total("other-contest", 101, null));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void ThreeSeatsUseFinalScoresAndMoveCustomTeamsWithThePlayer()
    {
        var settings = new V27Settings();
        settings.Players[3].AccountId = 101;
        settings.Players[3].TeamName = "手工队名";
        settings.Players[3].TeamNameLocked = true;
        settings.Players[3].AvatarPath = "assets/player.png";
        var reducer = new LiveStateReducer(settings);
        Assert.True(reducer.Apply(new BroadcastApiState { Observe = Game("first", [101, 102, 103], [30000, 40000, 35000]) },
            bindPlayerAccounts: true));

        var display = reducer.Current;
        Assert.True(display.Ended);
        Assert.Equal([30000, 40000, 35000], display.Players.Select(player => player.Score));
        Assert.Equal("手工队名", display.Players[0].TeamName);
        Assert.Equal("assets/player.png", display.Players[0].AvatarPath);
        Assert.Equal("API 队名", display.Players[1].TeamName);
        Assert.Equal(0, settings.Players[3].AccountId);

        Assert.True(reducer.Apply(new BroadcastApiState
        {
            Observe = new()
            {
                GameUuid = "four",
                Players = Enumerable.Range(0, 4).Select(seat => new BroadcastPlayerState
                {
                    Seat = seat, AccountId = 101 + seat, Wind = seat, Score = 25000
                }).ToArray()
            }
        }, bindPlayerAccounts: true));
        Assert.Equal(4, reducer.Current.Players.Count);
        Assert.Equal("手工队名", reducer.Current.Players[0].TeamName);
    }

    private static ObsOverlayState ProjectCards(LiveDisplayState display, V27Settings settings, Dictionary<long, decimal> prior) =>
        ObsOverlayProjection.Build(display, settings, settings.OverlayStyle, settings.OverlayStyle,
            new VerticalCardPublication(settings), _ => null, null, new Dictionary<long, decimal>(), prior, null).Published;

    [Fact]
    public void OrdinaryCardsKeepSeatTieBreakAndAddRiichiOnlyOnce()
    {
        Assert.Equal(new decimal[] { 16, 5, -5, -16 },
            FourPlayerPoints.CalculatePoints([25000, 25000, 25000, 24000], 1));
        var settings = new V27Settings { OverlayStyle = OverlayLayoutStyle.VerticalMatch };
        var reducer = new LiveStateReducer(settings);
        Assert.True(reducer.Apply(new BroadcastApiState
        {
            Observe = Game("ordinary", [101, 102, 103, 104], [30000, 40000, 20000, 10000])
        }));
        var display = reducer.Current;
        display = display with { Players = display.Players.Select(p => p with { TotalPoints = 12m }).ToArray() };
        var points = FourPlayerPoints.Project(display);
        Assert.Equal(new PlayerPoints(10m, 22m), points[0]);
        Assert.Equal(new PlayerPoints(30m, 42m), points[1]);
        var cards = ObsOverlayProjection.Build(display, settings, settings.OverlayStyle, settings.OverlayStyle,
            new VerticalCardPublication(settings), _ => null, null, new Dictionary<long, decimal>(), new Dictionary<long, decimal>(), points).Published;
        Assert.Equal(22m, cards.Players[0].TotalPoints);
        Assert.Equal(30m, cards.Players[1].GamePoints);
        Assert.Throws<ArgumentException>(() => FourPlayerPoints.Project(display with { Players = display.Players.Take(3).ToArray() }));
    }

    private static BroadcastObserveState Game(string uuid, long[] accounts, int[] scores, bool ended = true) => new()
    {
        GameUuid = uuid,
        Ended = ended,
        Round = new() { Chang = 1, Ju = 2 },
        Players = accounts.Select((id, seat) => new BroadcastPlayerState
        {
            Seat = seat, AccountId = id, Wind = seat, TeamName = "API 队名", Score = accounts.Length == 3 ? 35000 : 25000
        }).ToArray(),
        FinalRanking = scores.Select((score, seat) => (score, seat)).OrderByDescending(player => player.score)
            .Select((player, index) => new BroadcastFinalRankingState
            {
                Rank = index + 1, Seat = player.seat, AccountId = accounts[player.seat], TotalPoint = player.score
            }).ToArray()
    };
}
