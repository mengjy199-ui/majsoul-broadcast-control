using System.IO;

namespace MajsoulBroadcastScorer.V27.Services;

public static class ObsOverlayPage
{
    public static string Html { get; } = Read("overlay.html")
        .Replace("<!-- OVERLAY_STYLE -->", Read("overlay.css"), StringComparison.Ordinal)
        .Replace("<!-- OVERLAY_SCRIPT -->", string.Join("\n",
            Read("overlay-runtime.js"), Read("overlay-reversal.js"), Read("overlay-layout.js"),
            Read("overlay-sixiang.js"), Read("overlay-refresh.js")), StringComparison.Ordinal);

    private static string Read(string name)
    {
        using var resource = typeof(ObsOverlayPage).Assembly.GetManifestResourceStream("Obs." + name)
            ?? throw new InvalidOperationException("缺少 OBS 页面资源：" + name);
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd();
    }
}
