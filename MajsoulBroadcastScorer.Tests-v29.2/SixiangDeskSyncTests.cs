using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.Tests.V27;

public sealed class SixiangDeskSyncTests
{
    private static readonly SixiangDeskScoreFrame Points = new("game-1",
    [
        new("青龙", 20.3m, 22m), new("白虎", 0m, 31m),
        new("朱雀", -11.8m, -10m), new("玄武", -8.5m, -43m)
    ]);

    [Fact]
    public async Task LiveWritesOnlyMergedIngameAndKeepsPortraitsWithNicknames()
    {
        await using var desk = new MockDesk();
        using var client = new SixiangOverlaySyncClient();
        var before = desk.State.DeepClone();
        var options = desk.Options;
        Assert.True((await client.TestAsync(options.BaseUrl)).Succeeded);
        Assert.Equal(["GET"], desk.Methods);
        Assert.True((await client.WriteAsync(options, Points, SixiangDeskWrite.Live, false)).Succeeded);
        Assert.Equal(["GET", "GET", "POST"], desk.Methods);
        Assert.Equal(["ingame"], desk.LastPatch!.Select(pair => pair.Key).ToArray());

        var after = desk.State;
        foreach (var field in new[] { "bracket", "playerCard", "schedules", "ending", "running", "endTimeMs", "pausedSec", "activeSchedule" })
            Assert.True(JsonNode.DeepEquals(before[field], after[field]), field);
        foreach (var field in new[] { "stageTitle", "ruleText", "casters", "rotateSec", "games", "currentGame", "unknownIngame" })
            Assert.True(JsonNode.DeepEquals(before["ingame"]![field], after["ingame"]![field]), field);
        var rows = after["ingame"]!["livePlayers"]!.AsArray();
        Assert.Equal(["朱雀", "白虎", "玄武", "青龙"], Column(rows, "name"));
        Assert.Equal(["-11.8", "0.0", "-8.5", "+20.3"], Column(rows, "currentPt"));
        Assert.Equal(["-10.0", "+31.0", "-43.0", "+22.0"], Column(rows, "totalPt"));
        for (var i = 0; i < rows.Count; i++)
            foreach (var field in new[] { "portrait", "scale", "posX", "posY", "extra" })
                Assert.True(JsonNode.DeepEquals(before["ingame"]!["livePlayers"]![i]![field], rows[i]![field]), field);
    }

    [Fact]
    public async Task SettlementSortsBothTablesAndPreservesOtherGamesAndStandingColumns()
    {
        await using var desk = new MockDesk();
        using var client = new SixiangOverlaySyncClient();
        var before = desk.State.DeepClone();
        var result = await client.WriteAsync(desk.Options with { TargetGameIndex = 2 }, Points, SixiangDeskWrite.Settlement, false);
        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(["GET", "POST"], desk.Methods);
        Assert.Equal(["ingame", "ending"], desk.LastPatch!.Select(pair => pair.Key).ToArray());

        var after = desk.State;
        Assert.Equal(3, (int)after["ingame"]!["currentGame"]!);
        Assert.True(JsonNode.DeepEquals(before["ingame"]!["livePlayers"], after["ingame"]!["livePlayers"]));
        foreach (var index in new[] { 0, 1, 3 })
            Assert.True(JsonNode.DeepEquals(before["ingame"]!["games"]![index], after["ingame"]!["games"]![index]));
        var game = after["ingame"]!["games"]![2]!;
        Assert.True((bool)game["enabled"]!);
        Assert.Equal("第3半庄", (string?)game["label"]);
        Assert.Equal("保留", (string?)game["note"]);
        Assert.Equal(["青龙", "白虎", "玄武", "朱雀"], Column(game["results"]!.AsArray(), "name"));
        Assert.Equal(["+20.3", "0.0", "-8.5", "-11.8"], Column(game["results"]!.AsArray(), "score"));

        var standings = after["ending"]!["standings"]!.AsArray();
        Assert.Equal(["白虎", "青龙", "朱雀", "玄武"], Column(standings, "name"));
        Assert.Equal(["+31.0", "+22.0", "-10.0", "-43.0"], Column(standings, "total"));
        Assert.Equal(["0.0", "+20.3", "-11.8", "-8.5"], standings.Select(row => row!["scores"]![2]!.GetValue<string>()).ToArray());
        foreach (var row in standings)
        {
            var original = before["ending"]!["standings"]!.AsArray().Single(entry =>
                (string?)entry!["name"] == (string?)row!["name"]);
            foreach (var column in new[] { 0, 1, 3 })
                Assert.Equal((string?)original!["scores"]![column], (string?)row!["scores"]![column]);
            Assert.Equal((string?)original!["custom"], (string?)row!["custom"]);
        }
        foreach (var field in new[] { "title", "subtitle", "showStandings", "mode" })
            Assert.True(JsonNode.DeepEquals(before["ending"]![field], after["ending"]![field]), field);
        foreach (var field in new[] { "bracket", "playerCard", "schedules", "running", "endTimeMs", "pausedSec" })
            Assert.True(JsonNode.DeepEquals(before[field], after[field]), field);
    }

    [Fact]
    public async Task FallbackKeepsRowsReservedForLaterExactNameMatches()
    {
        await using var desk = new MockDesk();
        using var client = new SixiangOverlaySyncClient();
        var switched = Points with
        {
            Players = [new("替补", 0m, 1m), Points.Players[0], Points.Players[2], Points.Players[3]]
        };
        Assert.True((await client.WriteAsync(desk.Options, switched, SixiangDeskWrite.Live, false)).Succeeded);
        var rows = desk.State["ingame"]!["livePlayers"]!.AsArray();
        Assert.Equal(["朱雀", "替补", "玄武", "青龙"], Column(rows, "name"));
        Assert.Equal(["portrait-0", "portrait-1", "portrait-2", "portrait-3"], Column(rows, "portrait"));
    }

    [Fact]
    public async Task DisabledAndRehearsalDoNotSendAndAutomaticSettlementDeduplicatesAcrossRestarts()
    {
        await using var desk = new MockDesk();
        using var client = new SixiangOverlaySyncClient();
        Assert.False((await client.WriteAsync(desk.Options with { Enabled = false }, Points, SixiangDeskWrite.Live, false)).Succeeded);
        foreach (var kind in Enum.GetValues<SixiangDeskWrite>())
        {
            var blocked = await client.WriteAsync(desk.Options, Points, kind, true);
            Assert.False(blocked.Succeeded);
            Assert.Contains("彩排", blocked.Message);
        }
        Assert.Empty(desk.Methods);

        var two = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            client.WriteAsync(desk.Options, Points, SixiangDeskWrite.AutomaticSettlement, false)));
        Assert.Single(two, result => result.Succeeded);
        Assert.Equal(["GET", "POST"], desk.Methods);
        var settings = new V27Settings { SixiangDeskSync = desk.Options with { AutoAdvance = true } };
        settings.SixiangDeskSync = settings.SixiangDeskSync.MarkSynced(Points.GameUuid, 0);
        Assert.Equal(1, settings.SixiangDeskSync.TargetGameIndex);
        Assert.Equal(1, settings.SixiangDeskSync.MarkSynced(Points.GameUuid, 1).TargetGameIndex);
        var reloaded = V27SettingsJson.Deserialize(V27SettingsJson.Serialize(settings));
        using var restarted = new SixiangOverlaySyncClient();
        Assert.False((await restarted.WriteAsync(reloaded.SixiangDeskSync, Points, SixiangDeskWrite.AutomaticSettlement, false)).Succeeded);
        Assert.Equal(["GET", "POST"], desk.Methods);
    }

    [Fact]
    public async Task BadPayloadAndOfflineServiceReturnStatusWithoutAnUnconfirmedWrite()
    {
        await using var desk = new MockDesk { OverrideGet = "[]" };
        using var client = new SixiangOverlaySyncClient();
        var failed = await client.WriteAsync(desk.Options, Points, SixiangDeskWrite.AutomaticSettlement, false);
        Assert.False(failed.Succeeded);
        Assert.Equal(["GET"], desk.Methods);
        desk.OverrideGet = "{not json";
        Assert.Contains("JSON", (await client.TestAsync(desk.Options.BaseUrl)).Message);
        var offline = new TcpListener(IPAddress.Loopback, 0);
        offline.Start();
        var offlinePort = ((IPEndPoint)offline.LocalEndpoint).Port;
        offline.Stop();
        var offlineResult = await client.TestAsync($"http://127.0.0.1:{offlinePort}");
        Assert.False(offlineResult.Succeeded);
        Assert.Matches("无法连接|超时", offlineResult.Message);
        desk.OverrideGet = null;
        Assert.True((await client.WriteAsync(desk.Options, Points, SixiangDeskWrite.AutomaticSettlement, false)).Succeeded);
        Assert.Equal(["GET", "GET", "GET", "POST"], desk.Methods);
    }

    [Fact]
    public async Task CancellationDuringGetAndTimeoutNeverProceedToPost()
    {
        var getStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var desk = new MockDesk
        {
            BeforeGet = async token =>
            {
                getStarted.TrySetResult();
                await release.Task.WaitAsync(token);
            }
        };
        using var client = new SixiangOverlaySyncClient();
        using var cancellation = new CancellationTokenSource();
        var write = client.WriteAsync(desk.Options, Points, SixiangDeskWrite.Settlement, false, cancellation.Token);
        await getStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
        cancellation.Cancel();
        Assert.Contains("取消", (await write).Message);
        release.TrySetResult();

        await using var slow = new MockDesk
        {
            BeforeGet = token => Task.Delay(Timeout.InfiniteTimeSpan, token)
        };
        Assert.Contains("超时", (await client.WriteAsync(slow.Options, Points, SixiangDeskWrite.Settlement, false)).Message);
        Assert.Equal(["GET"], desk.Methods);
        Assert.Equal(["GET"], slow.Methods);
    }

    [Fact]
    public void ScoresUseActualSettlementAndTheSameFourPlayerPointsAsObs()
    {
        var state = RehearsalScenario.Create(RehearsalStep.Settlement, DateTimeOffset.UnixEpoch).Observe!;
        var accounts = state.Players.ToDictionary(player => player.AccountId, player => 8m - player.Seat);
        var frame = SixiangDeskScores.Settlement(state, player => player.Nickname, accounts);
        Assert.True(BroadcastApiProtocol.TryGetFinalScores(state, out var final));
        var expected = ReversalConditionCalculator.CalculatePoints(final);
        Assert.Equal(expected, frame.Players.Select(player => player.Current).ToArray());
        Assert.Equal(expected.Select((value, seat) => value + accounts[state.Players[seat].AccountId]),
            frame.Players.Select(player => player.Total));
        var reducer = new LiveStateReducer(new V27Settings());
        reducer.Apply(RehearsalScenario.Create(RehearsalStep.Midgame, DateTimeOffset.UnixEpoch));
        var display = reducer.Current;
        var live = SixiangDeskScores.Live(display, accounts);
        Assert.Equal(ReversalConditionCalculator.CalculatePoints(display.Players.Select(player => player.Score).ToArray(), 2),
            live.Players.Select(player => player.Current).ToArray());
    }

    [Fact]
    public void SettingsDefaultOffAndAcceptOnlyLoopbackHttpServiceAddresses()
    {
        var settings = V27SettingsJson.Deserialize("{\"sixiangDeskSync\":null}");
        Assert.False(settings.SixiangDeskSync.Enabled);
        Assert.True(settings.SixiangDeskSync.AutoSyncOnSettlement);
        Assert.False(settings.SixiangDeskSync.AutoAdvance);
        Assert.Equal(0, settings.SixiangDeskSync.TargetGameIndex);
        Assert.True(SixiangOverlaySyncClient.TryEndpoint(settings.SixiangDeskSync.BaseUrl, out var uri));
        Assert.Equal("http://127.0.0.1:8765/api/state", uri!.AbsoluteUri);
        Assert.True(SixiangOverlaySyncClient.TryEndpoint("http://localhost:8765/", out _));
        Assert.False(SixiangOverlaySyncClient.TryEndpoint("http://example.com:8765/", out _));
        Assert.False(SixiangOverlaySyncClient.TryEndpoint("http://name@127.0.0.1:8765/", out _));
    }

    private static string[] Column(JsonArray rows, string property) => rows.Select(row => row![property]!.GetValue<string>()).ToArray();

    private sealed class MockDesk : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _lifetime = new(TimeSpan.FromSeconds(15));
        private readonly Task _serve;
        public JsonObject State { get; } = MakeState();
        public List<string> Methods { get; } = [];
        public JsonObject? LastPatch { get; private set; }
        public string? OverrideGet { get; set; }
        public Func<CancellationToken, Task>? BeforeGet { get; init; }

        public MockDesk()
        {
            _listener.Start();
            Options = new() { Enabled = true, BaseUrl = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}" };
            _serve = ServeAsync(_lifetime.Token);
        }

        public SixiangDeskSyncSettings Options { get; }

        private async Task ServeAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                using var connection = await _listener.AcceptTcpClientAsync(token);
                await using var stream = connection.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                var line = (await reader.ReadLineAsync(token))?.Split(' ');
                Assert.NotNull(line);
                Assert.Equal("/api/state", line[1]);
                var length = 0;
                while (await reader.ReadLineAsync(token) is { Length: > 0 } header)
                    if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        length = int.Parse(header[(header.IndexOf(':') + 1)..]);
                Methods.Add(line[0]);
                if (line[0] == "POST")
                {
                    Assert.True(length > 0);
                    // The client sends JSON using the default encoder, so the request bytes are ASCII.
                    var payload = new char[length];
                    Assert.Equal(length, await reader.ReadBlockAsync(payload.AsMemory(), token));
                    LastPatch = JsonNode.Parse(new string(payload))!.AsObject();
                    foreach (var (name, value) in LastPatch) State[name] = value?.DeepClone();
                }
                else if (BeforeGet is { } beforeGet) await beforeGet(token);
                var body = Encoding.UTF8.GetBytes(line[0] == "GET" && OverrideGet is not null
                    ? OverrideGet : State.ToJsonString());
                try
                {
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(
                        $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"), token);
                    await stream.WriteAsync(body, token);
                }
                catch (IOException) when (BeforeGet is not null) { } // The cancellation test closes the requesting socket.
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _lifetime.CancelAsync();
            try { await _serve; }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
            finally
            {
                _listener.Stop();
                _lifetime.Dispose();
            }
        }
    }

    private static JsonObject MakeState()
    {
        string[] names = ["朱雀", "白虎", "玄武", "青龙"];
        return new()
        {
            ["running"] = true, ["endTimeMs"] = 12345, ["pausedSec"] = 60, ["activeSchedule"] = 1,
            ["bracket"] = new JsonObject { ["champion"] = "TBD" },
            ["playerCard"] = new JsonObject { ["visible"] = true, ["profiles"] = new JsonArray("保留") },
            ["schedules"] = new JsonArray("小组赛", "决赛"),
            ["ingame"] = new JsonObject
            {
                ["stageTitle"] = "对决", ["casters"] = "解说 A / B", ["ruleText"] = "累计精算点",
                ["rotateSec"] = 12, ["currentGame"] = 1, ["totalGames"] = 4, ["unknownIngame"] = 32,
                ["livePlayers"] = new JsonArray(names.Select((name, index) => (JsonNode)new JsonObject
                {
                    ["name"] = name, ["currentPt"] = "—", ["totalPt"] = "—", ["portrait"] = $"portrait-{index}",
                    ["scale"] = index + 1.5, ["posX"] = 17 + index, ["posY"] = 13 - index, ["extra"] = index
                }).ToArray()),
                ["games"] = new JsonArray(Enumerable.Range(1, 4).Select(number => (JsonNode)new JsonObject
                {
                    ["label"] = $"第{number}半庄", ["enabled"] = number == 1, ["note"] = "保留",
                    ["results"] = new JsonArray(names.Select(name => (JsonNode)new JsonObject
                        { ["name"] = name, ["score"] = "+1.0" }).ToArray())
                }).ToArray())
            },
            ["ending"] = new JsonObject
            {
                ["mode"] = "ended", ["title"] = "结束", ["subtitle"] = "自定义副标题", ["showStandings"] = false,
                ["standings"] = new JsonArray(names.Select((name, index) => (JsonNode)new JsonObject
                {
                    ["name"] = name, ["scores"] = new JsonArray($"+{index}.0", $"-{index}.0", "—", $"+{index + 5}.0"),
                    ["total"] = "0.0", ["custom"] = $"keep-{index}"
                }).ToArray())
            }
        };
    }
}
