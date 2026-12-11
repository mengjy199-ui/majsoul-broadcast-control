using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.Tests.V27;

public sealed class RehearsalTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(56);

    [Theory]
    [InlineData(RehearsalStep.Opening, 0, 0, 0, 0)]
    [InlineData(RehearsalStep.Midgame, 0, 2, 1, 2)]
    [InlineData(RehearsalStep.DecidingRound, 1, 3, 2, 1)]
    [InlineData(RehearsalStep.Settlement, 1, 3, 2, 0)]
    [InlineData(RehearsalStep.NewSeating, 0, 0, 0, 0)]
    public void EveryScenePassesTheLiveProtocolAndKeepsTheSameFourAccounts(
        RehearsalStep step, int wind, int round, int honba, int sticks)
    {
        var state = RehearsalScenario.Create(step, Now).Observe!;
        BroadcastApiProtocol.Validate(state);
        Assert.Equal((wind, round, honba, sticks), (state.Round.Chang, state.Round.Ju, state.Round.Ben, state.RiichiSticks));
        Assert.Equal(100000, state.Players.Sum(player => player.Score) + sticks * 1000);
        Assert.Equal([0, 1, 2, 3], state.Players.Select(player => player.Wind).Order().ToArray());
        Assert.Equal(RehearsalScenario.Create(RehearsalStep.Opening, Now).Observe!.Players.Select(player => player.AccountId).Order(),
            state.Players.Select(player => player.AccountId).Order());
        Assert.Equal(step == RehearsalStep.Settlement, BroadcastApiProtocol.TryGetFinalScores(state, out _));
        if (step == RehearsalStep.Midgame) Assert.Equal(2, state.Players.Count(player => player.Riichi));
    }

    [Theory]
    [InlineData(OverlayLayoutStyle.SixiangCards)]
    [InlineData(OverlayLayoutStyle.SixiangReversal)]
    public async Task SettlementAndReseatingStayInMemoryAndDeduplicateAcrossStyles(OverlayLayoutStyle style)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new V27Settings { AccountName = "live-account", ContestId = "live-contest", GapSelectedSeat = 1 };
            settings.Players[1].SixiangPortrait = new() { Path = "portrait-1.png", Scale = 4.25, PosX = -11, PosY = 21 };
            settings.Players[1].AvatarPath = "legacy.png";
            var liveJson = V27SettingsJson.Serialize(settings);
            var store = new SettingsStore(directory.FullName);
            await store.SaveAsync(settings);
            var reports = directory.CreateSubdirectory("reports");
            foreach (var name in new[] { "sixiang-points.json", "frieren-four-totals.json", "sanma-totals.json", "live.rounds.json", "live.rounds.csv" })
                File.WriteAllText(Path.Combine(reports.FullName, name), "{}");
            var before = Snapshot(directory);

            var session = new RehearsalSession(settings, Now);
            Assert.Empty(session.Settings.AccountName);
            Assert.All(session.SixiangPrior.Values, value => Assert.Equal(0, value));
            var account = session.Display.Players[1].AccountId;
            session.SetPrior(account, 12m);
            session.Settings.OverlayStyle = style;
            session.Show(RehearsalStep.Settlement, Now);
            session.Settings.OverlayStyle = style == OverlayLayoutStyle.SixiangCards
                ? OverlayLayoutStyle.SixiangReversal : OverlayLayoutStyle.SixiangCards;
            session.Show(RehearsalStep.Settlement, Now.AddSeconds(1));
            Assert.Single(session.Settlements);
            var final = session.Settlements.Values.Single();
            Assert.True(BroadcastApiProtocol.TryGetFinalScores(final, out var scores));
            var netPoints = ReversalConditionCalculator.CalculatePoints(scores)[1];
            Assert.Equal(netPoints, session.RecordedPoints(account));
            Assert.Equal(12m, session.SixiangPrior[account]);
            session.Show(RehearsalStep.NewSeating, Now.AddSeconds(2));
            Assert.Equal(12m + netPoints, session.SixiangPrior[account]);
            Assert.Equal((scores[1] - 25000) / 1000m, session.DeltaPrior[account]);
            var moved = Assert.Single(session.Display.Players, player => player.AccountId == account);
            Assert.Equal(3, moved.Seat);
            Assert.Equal(3, session.Settings.GapSelectedSeat);
            Assert.Equal(settings.Players[1].SixiangPortrait, session.Settings.Players[moved.Seat].SixiangPortrait);
            Assert.NotSame(settings.Players[1].SixiangPortrait, session.Settings.Players[moved.Seat].SixiangPortrait);
            Assert.Equal("legacy.png", moved.AvatarPath);
            session.Settings.Players[moved.Seat].SixiangPortrait.Scale = 6;
            session.Settings.LogoLayout.X += 20;
            Assert.Equal(liveJson, V27SettingsJson.Serialize(settings));
            Assert.Equal(before, Snapshot(directory));
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public async Task ObsSandboxUsesAllFourStylesAndRestoresLiveAndPreviewTogether()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new V27Settings { OverlayStyle = OverlayLayoutStyle.VerticalMatch, GapSelectedSeat = 2 };
            var portraitPath = Path.Combine(directory.FullName, "test.png");
            await File.WriteAllBytesAsync(portraitPath, [1, 2, 3]);
            settings.Players[2].SixiangPortrait.Path = "test.png";
            var live = new LiveStateReducer(settings);
            var liveDisplay = live.Current;
            var liveProjection = ObsOverlayProjection.Build(liveDisplay, settings,
                OverlayLayoutStyle.VerticalMatch, OverlayLayoutStyle.GapConditions, new(settings),
                _ => null, null, new Dictionary<long, decimal>(), new Dictionary<long, decimal>(), null);
            var port = ReservePort();
            using var server = new ObsOverlayServer(port);
            server.Start();
            server.Update(liveProjection.Published, liveProjection.Preview, liveProjection.Assets);
            using var client = new HttpClient { BaseAddress = new($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(5) };
            var real = await ReadFrameAsync(client, "/api/state");
            var preview = await ReadFrameAsync(client, "/api/preview-state");
            var session = new RehearsalSession(settings, Now);
            session.Show(RehearsalStep.DecidingRound, Now);
            var account = session.Display.Players[2].AccountId;
            session.SetPrior(account, 12m);
            var modes = new Dictionary<OverlayLayoutStyle, string>
            {
                [session.CardStyle] = "verticalMatch", [OverlayLayoutStyle.GapConditions] = "gapConditions",
                [OverlayLayoutStyle.SixiangCards] = "sixiangCards", [OverlayLayoutStyle.SixiangReversal] = "sixiangReversal"
            };
            long lastRevision = 0;
            foreach (var (style, key) in modes)
            {
                session.Settings.OverlayStyle = style;
                server.PublishRehearsal(RehearsalOverlay.Build(session, path => path == "test.png" ? portraitPath : null));
                var frame = await ReadFrameAsync(client, "/api/state");
                var pre = await ReadFrameAsync(client, "/api/preview-state");
                Assert.Equal(key, frame.GetProperty("layoutStyle").GetString());
                Assert.Equal(frame.GetRawText(), pre.GetRawText());
                Assert.True(frame.GetProperty("isRehearsal").GetBoolean());
                Assert.True(frame.GetProperty("revision").GetInt64() > lastRevision);
                lastRevision = frame.GetProperty("revision").GetInt64();
                if (style == OverlayLayoutStyle.SixiangReversal)
                    Assert.Equal(12m, frame.GetProperty("selectedReversal").GetProperty("startPoints").GetDecimal());
            }
            Assert.Equal(new byte[] { 1, 2, 3 }, await client.GetByteArrayAsync("/asset/sixiang-portrait-2"));
            server.Update(liveProjection.Published with { MatchText = "late live update" }, liveProjection.Assets);
            Assert.True((await ReadFrameAsync(client, "/api/state")).GetProperty("isRehearsal").GetBoolean());
            var frozen = session.Display.Players.ToArray();
            session.Disconnect(Now);
            Assert.False(session.Display.ApiConnected);
            Assert.Equal(1, session.DiscardedFrames);
            Assert.Equal(frozen, session.Display.Players.ToArray());
            session.Reconnect();
            Assert.True(session.Display.ApiConnected);
            Assert.Equal(frozen, session.Display.Players.ToArray());
            server.EndRehearsal();
            var restored = await ReadFrameAsync(client, "/api/state");
            Assert.True(restored.GetProperty("revision").GetInt64() > lastRevision);
            Assert.Equal(WithoutRevision(real), WithoutRevision(restored));
            Assert.Equal(WithoutRevision(preview), WithoutRevision(await ReadFrameAsync(client, "/api/preview-state")));
            using var missing = await client.GetAsync("/asset/sixiang-portrait-2");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.Equal(liveDisplay, live.Current with { Players = liveDisplay.Players });
            Assert.Equal(liveDisplay.Players.ToArray(), live.Current.Players.ToArray());
        }
        finally { directory.Delete(true); }
    }

    private static string[] Snapshot(DirectoryInfo directory) =>
        directory.GetFiles("*", SearchOption.AllDirectories).OrderBy(file => file.FullName)
            .Select(file => file.FullName + "|" + Convert.ToBase64String(File.ReadAllBytes(file.FullName))).ToArray();

    private static string[] WithoutRevision(JsonElement frame) => frame.EnumerateObject()
        .Where(field => field.Name != "revision").Select(field => field.ToString()).ToArray();

    private static int ReservePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task<JsonElement> ReadFrameAsync(HttpClient client, string path)
    {
        using var document = JsonDocument.Parse(await client.GetStringAsync(path));
        return document.RootElement.Clone();
    }
}
