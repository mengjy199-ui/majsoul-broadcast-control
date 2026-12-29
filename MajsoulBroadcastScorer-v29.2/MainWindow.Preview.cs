using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private async Task InitializePreviewAsync()
    {
        try
        {
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MajsoulBroadcastScorer-v0.292",
                "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
            if (_closingToolWindows) return;
            await PreviewWebView.EnsureCoreWebView2Async(environment);
            if (_closingToolWindows) return;
            PreviewWebView.DefaultBackgroundColor = System.Drawing.Color.Transparent;
            PreviewWebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            PreviewWebView.CoreWebView2.Settings.AreDevToolsEnabled = false;
            PreviewWebView.CoreWebView2.WebMessageReceived += PreviewWebMessageReceived;
            PreviewWebView.Source = new Uri(ObsOverlayServer.OverlayUrl + "?preview=1");
            PreviewErrorText.Visibility = Visibility.Collapsed;
            ResizePreview();
        }
        catch (Exception exception)
        {
            if (_closingToolWindows) return;
            PreviewErrorText.Text = "实时预览启动失败，但 OBS 页面仍可使用。请安装或修复 Microsoft Edge WebView2 Runtime。\n\n" + exception.Message;
            PreviewErrorText.Visibility = Visibility.Visible;
        }
    }

    private void PreviewContent_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Limit the frame rather than stretching a landscape preview into a tall sidebar.
        PreviewRow.MaxHeight = Math.Ceiling(e.NewSize.Width * 9 / 16) + 2;
    }

    private void PreviewHost_SizeChanged(object sender, SizeChangedEventArgs e) => ResizePreview();

    private void ResizePreview()
    {
        if (PreviewHost.ActualWidth <= 0 || PreviewHost.ActualHeight <= 0)
            return;
        const double ratio = 16d / 9d;
        if (PreviewHost.ActualWidth / PreviewHost.ActualHeight > ratio)
        {
            PreviewWebView.Height = PreviewHost.ActualHeight;
            PreviewWebView.Width = PreviewHost.ActualHeight * ratio;
        }
        else
        {
            PreviewWebView.Width = PreviewHost.ActualWidth;
            PreviewWebView.Height = PreviewHost.ActualWidth / ratio;
        }
    }

    private void PreviewWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (IsRehearsing) return;
        try
        {
            using var document = JsonDocument.Parse(e.WebMessageAsJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String ||
                type.GetString() != "asset-moved" ||
                !root.TryGetProperty("kind", out var kindValue) || kindValue.ValueKind != JsonValueKind.String ||
                !TryGetCoordinate(root, "x", out var x) || !TryGetCoordinate(root, "y", out var y))
                return;
            var kind = kindValue.GetString();
            var layout = kind == "logo"
                ? _settings.LogoLayout
                : kind == "bottom-left" ? _settings.BottomLeftLayout : null;
            if (layout is null)
                return;
            layout.X = x;
            layout.Y = y;
            layout.Clamp(1920, 1080);
            WriteLayoutControls();
            SaveRefresh();
        }
        catch (JsonException)
        {
            // 忽略网页发来的无效拖动消息。
        }
    }

    private static bool TryGetCoordinate(JsonElement root, string name, out double coordinate)
    {
        coordinate = 0;
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetDouble(out coordinate) && double.IsFinite(coordinate);
    }

    private static BitmapImage? LoadBitmap(string? path, int decodePixelWidth = 0)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            if (decodePixelWidth > 0) bitmap.DecodePixelWidth = decodePixelWidth;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch { return null; }
    }
}
