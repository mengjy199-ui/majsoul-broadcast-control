using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.V27;

public partial class RehearsalWindow : Window
{
    private static readonly string[] SceneNames = ["开局", "中盘", "决胜局", "终局结算", "换座开局"];
    private static readonly KeyValuePair<SixiangNumber, string>[] Numbers =
    [
        new(SixiangNumber.GamePoints, "本场精算点"), new(SixiangNumber.TotalPoints, "累计精算点"),
        new(SixiangNumber.Score, "当前分数"), new(SixiangNumber.GameDelta, "本半庄得失分"),
        new(SixiangNumber.TotalDelta, "累计得失分"), new(SixiangNumber.Hidden, "隐藏")
    ];

    private readonly RehearsalSession _session;
    private readonly Func<string?, string?> _resolveLiveAsset;
    private readonly Action<ObsProjection> _publish;
    private readonly Dictionary<string, string> _temporaryAssets = new(StringComparer.Ordinal);
    private CancellationTokenSource? _sequence;
    private bool _updating;
    private bool _connectionDrilled;

    internal RehearsalWindow(RehearsalSession session, Func<string?, string?> resolveLiveAsset, Action<ObsProjection> publish)
    {
        _session = session;
        _resolveLiveAsset = resolveLiveAsset;
        _publish = publish;
        _updating = true;
        InitializeComponent();
        StyleBox.ItemsSource = new KeyValuePair<OverlayLayoutStyle, string>[]
        {
            new(_session.CardStyle, "选手卡"),
            new(OverlayLayoutStyle.GapConditions, "逆转分析"),
            new(OverlayLayoutStyle.SixiangCards, "四象战·纯选手框"),
            new(OverlayLayoutStyle.SixiangReversal, "四象战·逆转分析")
        };
        PrimaryBox.ItemsSource = Numbers.Where(option => option.Key != SixiangNumber.Hidden);
        SecondaryBox.ItemsSource = Numbers;
        StyleBox.SelectedValue = _session.Settings.OverlayStyle;
        PrimaryBox.SelectedValue = _session.Settings.SixiangPrimary;
        SecondaryBox.SelectedValue = _session.Settings.SixiangSecondary;
        _updating = false;
        Loaded += (_, _) => Draw();
    }

    private void Draw()
    {
        _publish(RehearsalOverlay.Build(_session, ResolveAsset));
        var display = _session.Display;
        _updating = true;
        StyleBox.SelectedValue = _session.Settings.OverlayStyle;
        NumbersRow.Visibility = _session.Settings.OverlayStyle == OverlayLayoutStyle.SixiangCards
            ? Visibility.Visible : Visibility.Collapsed;
        var seats = display.Players.Select(player => new KeyValuePair<int, string>(
            player.Seat, $"{WindText.FromCode(player.Wind)} · {player.Nickname}")).ToArray();
        if (!FocusBox.Items.Cast<KeyValuePair<int, string>>().SequenceEqual(seats))
            FocusBox.ItemsSource = seats;
        FocusBox.SelectedValue = _session.Settings.GapSelectedSeat;
        _updating = false;
        var prior = _session.SixiangPrior;
        PriorInput.Text = Signed(prior[display.Players[_session.Settings.GapSelectedSeat].AccountId]);
        Status.Text = $"第 {(_session.Step == RehearsalStep.NewSeating ? 2 : 1)} 半庄 · {display.RoundLabel} · {SceneNames[(int)_session.Step]}\n" +
            $"{display.ConnectionText} · {display.Honba} 本场 · {display.RiichiSticks} 供托" +
            (_session.DiscardedFrames > 0 ? $" · 已清除 {_session.DiscardedFrames} 条模拟待播" : string.Empty);
        LedgerSummary.Text = $"沙盒已结算 {_session.Settlements.Count} 场";
        if (_session.Settlements.Count > 0)
            LedgerSummary.Text += " · 已入账精算点\n" + string.Join("　", display.Players.Select(player =>
                $"{player.Nickname} {Signed(_session.RecordedPoints(player.AccountId))}"));
    }

    private string? ResolveAsset(string? path) =>
        path is not null && _temporaryAssets.TryGetValue(path, out var local) && File.Exists(local)
            ? local : _resolveLiveAsset(path);

    private void ShowScene(RehearsalStep step, OverlayLayoutStyle? style = null)
    {
        if (style is { } layout) _session.Settings.OverlayStyle = layout;
        _session.Show(step, DateTimeOffset.UtcNow);
        _connectionDrilled = false;
        Draw();
    }

    private void Scene_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<RehearsalStep>(tag, out var step))
        {
            _sequence?.Cancel();
            ShowScene(step);
        }
    }

    private async void Next_Click(object sender, RoutedEventArgs e)
    {
        _sequence?.Cancel();
        if (_session.Step < RehearsalStep.NewSeating) ShowScene(_session.Step + 1);
        else if (_connectionDrilled) ShowScene(RehearsalStep.Opening);
        else await RunSequenceAsync(DisconnectAndReconnectAsync);
    }

    private async void Disconnect_Click(object sender, RoutedEventArgs e) =>
        await RunSequenceAsync(DisconnectAndReconnectAsync);

    private async Task DisconnectAndReconnectAsync(CancellationToken token)
    {
        _session.Disconnect(DateTimeOffset.UtcNow);
        Draw();
        await Task.Delay(1000, token);
        token.ThrowIfCancellationRequested();
        _session.Reconnect();
        _connectionDrilled = true;
        Draw();
    }

    private async void Auto_Click(object sender, RoutedEventArgs e) => await RunSequenceAsync(async token =>
    {
        var timeline = new (int At, RehearsalStep Step, OverlayLayoutStyle Style)[]
        {
            (0, RehearsalStep.Opening, _session.CardStyle),
            (900, RehearsalStep.Opening, OverlayLayoutStyle.SixiangCards),
            (1800, RehearsalStep.Midgame, OverlayLayoutStyle.SixiangCards),
            (3600, RehearsalStep.DecidingRound, OverlayLayoutStyle.GapConditions),
            (4900, RehearsalStep.DecidingRound, OverlayLayoutStyle.SixiangReversal),
            (6400, RehearsalStep.Settlement, OverlayLayoutStyle.SixiangReversal),
            (7800, RehearsalStep.NewSeating, OverlayLayoutStyle.SixiangCards)
        };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var (at, step, style) in timeline)
        {
            await Task.Delay(Math.Max(0, at - (int)clock.ElapsedMilliseconds), token);
            token.ThrowIfCancellationRequested();
            ShowScene(step, style);
        }
        await Task.Delay(Math.Max(0, 9000 - (int)clock.ElapsedMilliseconds), token);
        token.ThrowIfCancellationRequested();
        await DisconnectAndReconnectAsync(token);
    });

    private async Task RunSequenceAsync(Func<CancellationToken, Task> run)
    {
        _sequence?.Cancel();
        using var current = new CancellationTokenSource();
        _sequence = current;
        try { await run(current.Token); }
        catch (OperationCanceledException) when (current.IsCancellationRequested) { }
        finally { if (_sequence == current) _sequence = null; }
    }

    private void Style_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || StyleBox.SelectedValue is not OverlayLayoutStyle style) return;
        _session.Settings.OverlayStyle = style;
        Draw();
    }

    private void Numbers_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || PrimaryBox.SelectedValue is not SixiangNumber primary ||
            SecondaryBox.SelectedValue is not SixiangNumber secondary) return;
        _session.Settings.SixiangPrimary = primary;
        _session.Settings.SixiangSecondary = secondary;
        Draw();
    }

    private void Focus_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || FocusBox.SelectedValue is not int seat) return;
        _session.Settings.GapSelectedSeat = seat;
        Draw();
    }

    private void Prior_Click(object sender, RoutedEventArgs e)
    {
        if (!decimal.TryParse(PriorInput.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var prior)
            || prior is < -99999m or > 99999m)
        {
            Status.Text = "请输入 -99999 到 +99999 之间的累计精算点。";
            return;
        }
        _session.SetPrior(_session.Display.Players[_session.Settings.GapSelectedSeat].AccountId, prior);
        Draw();
    }

    private void Portrait_Click(object sender, RoutedEventArgs e)
    {
        var player = _session.Settings.Players[_session.Settings.GapSelectedSeat];
        var dialog = new OpenFileDialog
        {
            Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp", CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        var file = new FileInfo(dialog.FileName);
        if (!file.Exists || file.Length is <= 0 or > 50 * 1024 * 1024 ||
            file.Extension.ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp"))
        {
            Status.Text = "请选择一张 50 MB 以内的 PNG、JPG、WebP、GIF 或 BMP 图片。";
            return;
        }
        var key = $"rehearsal-portrait-{player.AccountId}";
        _temporaryAssets[key] = file.FullName;
        player.SixiangPortrait.Path = key;
        Draw();
    }

    private static string Signed(decimal points) => points.ToString("+0.0;-0.0;0.0", CultureInfo.CurrentCulture);
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        _sequence?.Cancel();
        base.OnClosed(e);
    }
}
