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
