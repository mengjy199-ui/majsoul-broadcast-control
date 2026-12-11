using System.IO;
using System.Text.Json;
using MajsoulBroadcastScorer.Core.V27;

namespace MajsoulBroadcastScorer.Tests.V27;

public sealed class FeedReliabilityTests
{
    [Theory]
    [InlineData("[]")]
    [InlineData("{\"type\":5}")]
    [InlineData("{\"type\":\"snapshot\",\"data\":{}}", false)]
    [InlineData("{\"type\":\"snapshot\",\"data\":[]}")]
    [InlineData("{\"type\":\"event\",\"event\":\"observe\",\"data\":{\"gameUuid\":\"game\",\"round\":null}}")]
    [InlineData("{\"type\":\"event\",\"event\":\"observe\",\"data\":{\"gameUuid\":\"game\",\"players\":[null,null,null,null]}}")]
    [InlineData("{\"type\":\"pong\",\"time\":9223372036854775807}")]
    public void InvalidJsonShapesAreReportedAsProtocolErrors(string json, bool invalid = true)
    {
        if (invalid) Assert.Throws<InvalidDataException>(() => BroadcastApiProtocol.Parse(json));
        else Assert.Equal(BroadcastMessageKind.Snapshot, BroadcastApiProtocol.Parse(json).Kind);
    }

    [Fact]
    public void PartialSeatChangeDoesNotLeaveAnAccountOrItsPresentationInTheVacatedSeat()
    {
        var settings = new V27Settings();
        var reducer = new LiveStateReducer(settings);
        Assert.True(reducer.Apply(State([11, 22, 33, 44], names: true), bindPlayerAccounts: true));
        settings.Players[0].AvatarPath = "assets/a.png";
        settings.Players[0].SixiangPortrait.Path = "assets/a-portrait.png";
        settings.Players[0].TotalPoints = 12m;

        Assert.True(reducer.Apply(State([0, 11, 33, 44]), bindPlayerAccounts: true));
        Assert.Equal(0, settings.Players[0].AccountId);
        Assert.Empty(settings.Players[0].AvatarPath);
        Assert.Empty(settings.Players[0].SixiangPortrait.Path);
        Assert.Equal(11, settings.Players[1].AccountId);
        Assert.Equal("assets/a.png", settings.Players[1].AvatarPath);
        Assert.Equal("assets/a-portrait.png", settings.Players[1].SixiangPortrait.Path);
        Assert.Equal(12m, settings.Players[1].TotalPoints);
        Assert.Equal("P11", reducer.Current.Players[1].Nickname);
        Assert.NotEqual("P11", reducer.Current.Players[0].Nickname);
    }

    [Fact]
    public void TerminalIdentityIsValidatedAndReconnectCannotRewindItsScores()
    {
        var reducer = new LiveStateReducer(new V27Settings());
        var mismatched = State([11, 22, 33, 44], ended: true, mismatch: true);
        Assert.False(BroadcastApiProtocol.TryGetFinalScores(mismatched.Observe!, out _));
        Assert.False(reducer.Apply(mismatched));
        Assert.True(reducer.Apply(State([11, 22, 33, 44], ended: true)));
        reducer.Apply(new BroadcastApiState());
        Assert.False(reducer.Apply(State([11, 22, 33, 44])));
        Assert.True(reducer.Current.Ended);
        Assert.Equal(31000, reducer.Current.Players[0].Score);
    }

    [Fact]
    public void NullLedgerEntryIsRejectedWithoutOverwritingTheSavedFile()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "book.json");
            File.WriteAllText(path, "{\"old\":null}");
            var ledger = new ScoreDeltaLedger(path, 4);
            Assert.Throws<JsonException>(() => ledger.Record("contest", State([11, 22, 33, 44], ended: true).Observe!));
            Assert.Equal("{\"old\":null}", File.ReadAllText(path));
        }
        finally { directory.Delete(true); }
    }

    private static BroadcastApiState State(long[] accounts, bool names = false, bool ended = false, bool mismatch = false) => new()
    {
        Observe = new()
        {
            GameUuid = "match", Ended = ended,
            Players = accounts.Select((id, seat) => new BroadcastPlayerState
                { Seat = seat, AccountId = id, Score = 25000, Wind = seat, Nickname = names ? $"P{id}" : "" }).ToArray(),
            FinalRanking = ended ? accounts.Select((id, seat) => new BroadcastFinalRankingState
            {
                Seat = seat, AccountId = mismatch && seat == 0 ? 999 : id, Rank = seat + 1, TotalPoint = 31000 - seat * 4000
            }).ToArray() : []
        }
    };
}
