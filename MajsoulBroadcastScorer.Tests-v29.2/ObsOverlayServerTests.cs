using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.Tests.V27;

public sealed class ObsOverlayServerTests
{
    [Fact]
    public async Task PublishedAndPreviewEndpoints_ReturnIndependentStyles()
    {
        var port = ReservePort();
        using var server = new ObsOverlayServer(port);
        server.Start();
        server.Update(
            State("verticalAvatar"),
            State("gapConditions") with { VerticalNameMode = "teamName", VerticalNumberMode = "score" },
            new Dictionary<string, string?>());

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        var published = JsonDocument.Parse(await client.GetStringAsync($"http://127.0.0.1:{port}/api/state"));
        var preview = JsonDocument.Parse(await client.GetStringAsync($"http://127.0.0.1:{port}/api/preview-state"));

        Assert.Equal("verticalAvatar", published.RootElement.GetProperty("layoutStyle").GetString());
        Assert.Equal("gapConditions", preview.RootElement.GetProperty("layoutStyle").GetString());
        Assert.Equal("nickname", published.RootElement.GetProperty("verticalNameMode").GetString());
        Assert.Equal("teamName", preview.RootElement.GetProperty("verticalNameMode").GetString());
        Assert.Equal("score", preview.RootElement.GetProperty("verticalNumberMode").GetString());
    }

    [Fact]
    public async Task SixiangEndpointsExposeIndependentNumberSelectionsAndLiveValues()
    {
        var port = ReservePort();
        using var server = new ObsOverlayServer(port);
        server.Start();
        var player = new ObsPlayerState(0, "东", "选手", "", 35300, 42.5m, 20.3m, 62.8m, true,
            false, false, 0, "default", false, 0)
        {
            SixiangGamePoints = 20.3m, SixiangTotalPoints = 62.8m, FrierenFourCumulative = 12.3m
        };
        var state = State("sixiangCards") with { Players = [player], SixiangPrimary = "Score", SixiangSecondary = "TotalDelta" };
        server.Update(state, state with { SixiangPrimary = "TotalPoints", SixiangSecondary = "Hidden" }, new Dictionary<string, string?>());
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        using var live = JsonDocument.Parse(await client.GetStringAsync($"http://127.0.0.1:{port}/api/state"));
        using var preview = JsonDocument.Parse(await client.GetStringAsync($"http://127.0.0.1:{port}/api/preview-state"));
        Assert.Equal("Score", live.RootElement.GetProperty("sixiangPrimary").GetString());
        Assert.Equal("TotalDelta", live.RootElement.GetProperty("sixiangSecondary").GetString());
        Assert.Equal("Hidden", preview.RootElement.GetProperty("sixiangSecondary").GetString());
        Assert.Equal("TotalPoints", preview.RootElement.GetProperty("sixiangPrimary").GetString());
        var displayed = live.RootElement.GetProperty("players")[0];
        Assert.Equal(62.8m, displayed.GetProperty("sixiangTotalPoints").GetDecimal());
        Assert.Equal(12.3m, displayed.GetProperty("frierenFourCumulative").GetDecimal());
    }

    [Fact]
    public async Task SixiangPortraitJsonAndAssetAreSeparateFromAvatar()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var avatar = Path.Combine(directory.FullName, "avatar.png");
            var portrait = Path.Combine(directory.FullName, "portrait.png");
            await File.WriteAllBytesAsync(avatar, [1, 2, 3]);
            await File.WriteAllBytesAsync(portrait, [4, 5, 6]);
            var port = ReservePort();
            using var server = new ObsOverlayServer(port);
            server.Start();
            var player = new ObsPlayerState(0, "东", "选手", "", 25000, 0, 0, 0, false, false, true, 11, "default", false, 0)
            {
                SixiangPortrait = new(true, 12, 1.8, 42, 27)
            };
            var key = ObsOverlayServer.SixiangPortraitAssetKey(0);
            Assert.Equal("sixiang-portrait-0", key);
            server.Update(State("sixiangCards") with { Players = [player] },
                new Dictionary<string, string?> { ["avatar-0"] = avatar, [key] = portrait });
            using var client = new HttpClient { BaseAddress = new($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(3) };
            using var json = JsonDocument.Parse(await client.GetStringAsync("/api/state"));
            var entry = json.RootElement.GetProperty("players")[0];
            Assert.Equal(11, entry.GetProperty("avatarVersion").GetInt64());
            var crop = entry.GetProperty("sixiangPortrait");
            Assert.True(crop.GetProperty("hasImage").GetBoolean());
            Assert.Equal(12, crop.GetProperty("version").GetInt64());
            Assert.Equal(1.8, crop.GetProperty("scale").GetDouble());
            Assert.Equal(42, crop.GetProperty("posX").GetDouble());
            Assert.Equal(27, crop.GetProperty("posY").GetDouble());
            Assert.Equal(new byte[] { 4, 5, 6 }, await client.GetByteArrayAsync("/asset/sixiang-portrait-0?v=12"));
            Assert.Equal(new byte[] { 1, 2, 3 }, await client.GetByteArrayAsync("/asset/avatar-0?v=11"));

            File.SetLastWriteTimeUtc(portrait, File.GetLastWriteTimeUtc(avatar));
            Assert.NotEqual(ObsOverlayServer.AssetVersion(avatar), ObsOverlayServer.AssetVersion(portrait));
            var replaced = player with { AvatarVersion = 639250000000000027L };
            server.Update(State("verticalAvatar") with { Players = [replaced] },
                new Dictionary<string, string?> { ["avatar-0"] = portrait });
            using var stale = await client.GetAsync("/asset/avatar-0?v=11");
            Assert.Equal(HttpStatusCode.NotFound, stale.StatusCode);
            Assert.Equal(new byte[] { 4, 5, 6 }, await client.GetByteArrayAsync("/asset/avatar-0?v=639250000000000000"));

            server.Update(State("sixiangReversal") with { Players = [player with { HasAvatar = false }] },
                new Dictionary<string, string?> { [key] = portrait });
            using var reversal = JsonDocument.Parse(await client.GetStringAsync("/api/state"));
            Assert.Equal("sixiangReversal", reversal.RootElement.GetProperty("layoutStyle").GetString());
            var reversed = reversal.RootElement.GetProperty("players")[0];
            Assert.False(reversed.GetProperty("hasAvatar").GetBoolean());
            Assert.Equal(crop.GetRawText(), reversed.GetProperty("sixiangPortrait").GetRawText());
            Assert.Equal(new byte[] { 4, 5, 6 }, await client.GetByteArrayAsync("/asset/sixiang-portrait-0?v=12"));
            using var legacyAvatar = await client.GetAsync("/asset/avatar-0");
            Assert.Equal(HttpStatusCode.NotFound, legacyAvatar.StatusCode);

            server.Update(State("verticalAvatar") with { Players = [player with { SixiangPortrait = null }] },
                new Dictionary<string, string?> { ["avatar-0"] = avatar });
            using var response = await client.GetAsync("/asset/sixiang-portrait-0");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal(new byte[] { 1, 2, 3 }, await client.GetByteArrayAsync("/asset/avatar-0"));
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public async Task ConcurrentPublicationKeepsRevisionsMonotonicAndPreviewInTheSameGeneration()
    {
        var port = ReservePort();
        using var server = new ObsOverlayServer(port);
        server.Start();
        var noAssets = new Dictionary<string, string?>();
        server.Update(State("live-0"), State("preview-0"), noAssets);
        using var client = new HttpClient { BaseAddress = new($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(5) };
        var writers = Enumerable.Range(1, 4).Select(lane => Task.Run(async () =>
        {
            for (var frame = 0; frame < 150; frame++)
            {
                var id = (lane * 200 + frame).ToString();
                server.Update(State("live-" + id), State("preview-" + id), noAssets);
                await Task.Yield();
            }
        })).ToArray();
        var readers = Enumerable.Range(0, 8).Select(async _ =>
        {
            long previous = 0;
            for (var sample = 0; sample < 40; sample++)
            {
                var pair = await Task.WhenAll(Read("/api/state"), Read("/api/preview-state"));
                Assert.True(pair[0].Revision >= previous);
                Assert.StartsWith("live-", pair[0].Layout);
                Assert.StartsWith("preview-", pair[1].Layout);
                if (pair[0].Revision == pair[1].Revision) Assert.Equal(pair[0].Layout[5..], pair[1].Layout[8..]);
                previous = pair[0].Revision;
            }
        });
        await Task.WhenAll(writers.Concat(readers));

        async Task<(long Revision, string Layout)> Read(string path)
        {
            using var json = JsonDocument.Parse(await client.GetStringAsync(path));
            return (json.RootElement.GetProperty("revision").GetInt64(),
                json.RootElement.GetProperty("layoutStyle").GetString()!);
        }
    }

    [Fact]
    public async Task IncompleteAndOverlongRequestsDoNotBlockOverlayRefresh()
    {
        var port = ReservePort();
        using var server = new ObsOverlayServer(port);
        server.Start();
        using var slow = new TcpClient();
        using var large = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        await slow.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
        await slow.GetStream().WriteAsync("GET /api/state HTTP/1.1\r\n"u8.ToArray(), timeout.Token);
        await large.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
        await large.GetStream().WriteAsync(new byte[16 * 1024], timeout.Token);
        Assert.Equal(0, await large.GetStream().ReadAsync(new byte[1], timeout.Token));
        using var client = new HttpClient { BaseAddress = new($"http://127.0.0.1:{port}") };
        Assert.Equal("{}", await client.GetStringAsync("/api/state", timeout.Token));
        Assert.Equal(0, await slow.GetStream().ReadAsync(new byte[1], timeout.Token));
    }

    [Fact]
    public async Task DisposingServerClosesIncompleteRequestsBeforeTheirDeadline()
    {
        var port = ReservePort();
        using var server = new ObsOverlayServer(port);
        server.Start();
        using var client = new TcpClient();
        using var connectTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await client.ConnectAsync(IPAddress.Loopback, port, connectTimeout.Token);
        await client.GetStream().WriteAsync("GET /overlay HTTP/1.1\r\n"u8.ToArray(), connectTimeout.Token);
        server.Dispose();
        using var closeTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { Assert.Equal(0, await client.GetStream().ReadAsync(new byte[1], closeTimeout.Token)); }
        catch (IOException error) when (error.InnerException is SocketException socket &&
            socket.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionAborted) { }
    }

    private static int ReservePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static ObsOverlayState State(string style) => new(
        style,
        string.Empty,
        string.Empty,
        string.Empty,
        0,
        0,
        true,
        false,
        0,
        50,
        50,
        new ObsAssetLayout(false, 0, 0, 0, 0, 0),
        new ObsAssetLayout(false, 0, 0, 0, 0, 0),
        0,
        [],
        [],
        null);
}
