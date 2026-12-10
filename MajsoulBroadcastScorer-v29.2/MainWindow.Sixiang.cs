using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private const string SixiangStyleName = "四象战·纯选手框";
    private static readonly KeyValuePair<SixiangNumber, string>[] SixiangNumbers =
    [
        new(SixiangNumber.GamePoints, "本场精算点"),
        new(SixiangNumber.TotalPoints, "累计精算点"),
        new(SixiangNumber.Score, "当前点棒"),
        new(SixiangNumber.GameDelta, "本半庄得失分"),
        new(SixiangNumber.TotalDelta, "累计得失分"),
        new(SixiangNumber.Hidden, "隐藏（不显示副行）")
    ];

    private readonly ScoreDeltaLedger _sixiangLedger = new(
        Path.Combine(AppContext.BaseDirectory, "reports", "sixiang-points.json"), 4, calculationPoints: true);
    private readonly Dictionary<(string Contest, long Account), (string Text, decimal Recorded)> _sixiangDrafts = [];
    private string? _sixiangError;
    private long _portraitChangeVersion;
    private long _portraitSavedVersion;
    private bool IsSixiang => _stylePublication.PublishedStyle == OverlayLayoutStyle.SixiangCards;
    private bool UsesSixiangPortrait => _stylePublication.PublishedStyle is
        OverlayLayoutStyle.SixiangCards or OverlayLayoutStyle.GapConditions;

    private bool UsesSixiangNumber(SixiangNumber number) =>
        _settings.SixiangPrimary == number || _settings.SixiangSecondary == number;

    private void InitializeSixiangControls()
    {
        foreach (var editor in _playerEditors)
            editor.Portrait.TransformEdited += transform => ApplySixiangTransform(editor.Seat, transform);
        SixiangPrimaryBox.ItemsSource = SixiangNumbers.Where(item => item.Key != SixiangNumber.Hidden);
        SixiangSecondaryBox.ItemsSource = SixiangNumbers;
        SixiangPrimaryBox.SelectedValue = _settings.SixiangPrimary;
        SixiangSecondaryBox.SelectedValue = _settings.SixiangSecondary;
    }

    private void UpdateSixiangPortraitEditor(PlayerEditorViewModel editor, SixiangPortraitSettings settings)
    {
        var portrait = editor.Portrait;
        portrait.ShowFor(UsesSixiangPortrait, IsSixiang);
        if (!UsesSixiangPortrait) return;

        var path = _settingsStore.ResolveAsset(settings.Path);
        var version = VersionOf(path);
        if (portrait.PreviewPath != path || portrait.PreviewVersion != version)
            portrait.SetPreview(path, version, path is null ? null : LoadBitmap(path, 192));
        if (settings.UsesLegacyFocus)
        {
            var aspect = portrait.Preview is BitmapSource { PixelHeight: > 0 } image
                ? (double)image.PixelWidth / image.PixelHeight : 0.0;
            settings.ConvertLegacyFocus(aspect);
        }
        portrait.SetTransform(settings);
    }

    private ObsSixiangPortraitState? CollectSixiangPortrait(int seat, IDictionary<string, string?> paths)
    {
        if (!UsesSixiangPortrait) return null;
        var portrait = _settings.Players[seat].SixiangPortrait;
        var path = _settingsStore.ResolveAsset(portrait.Path);
        paths[ObsOverlayServer.SixiangPortraitAssetKey(seat)] = path;
        return new(path is not null, VersionOf(path), portrait.Scale, portrait.PosX, portrait.PosY);
    }

    private void ApplySixiangTransform(int seat, SixiangPortraitSettings transform)
    {
        if (!IsSixiang || _savingChanges) return;
        var portrait = _settings.Players[seat].SixiangPortrait;
        portrait.Scale = transform.Scale;
        portrait.PosX = transform.PosX;
        portrait.PosY = transform.PosY;
        portrait.Normalize();
        _portraitChangeVersion++;
        UpdateObs(_reducer.Current);
    }

    private async void SixiangPortrait_Commit(object sender, RoutedEventArgs e) => await SaveSixiangPortraitAsync();

    private async Task SaveSixiangPortraitAsync()
    {
        var version = _portraitChangeVersion;
        if (version == _portraitSavedVersion) return;
        try
        {
            await _settingsStore.SaveAsync(_settings);
            _portraitSavedVersion = Math.Max(version, _portraitSavedVersion);
        }
        catch (Exception error)
        {
            PlayerInputStatusText.Text = "立绘设置保存失败：" + error.Message;
        }
    }

    private async Task PublishSixiangPortraitAsync(PlayerSlotSettings player)
    {
        _portraitChangeVersion++;
        UpdateSixiangPortraitEditor(_playerEditors[player.Seat], player.SixiangPortrait);
        UpdateObs(_reducer.Current);
        await SaveSixiangPortraitAsync();
    }

    private async void UploadSixiangPortrait_Click(object sender, RoutedEventArgs e)
    {
        if (!UsesSixiangPortrait || _savingChanges || sender is not Button { DataContext: PlayerEditorViewModel editor }) return;
        var original = _settings.Players[editor.Seat];
        var account = original.AccountId;
        var existingPath = original.SixiangPortrait.Path;
        var source = PickImage();
        if (source is null) return;
        try
        {
            if (LoadBitmap(source, 192) is null)
                throw new InvalidDataException("无法读取所选立绘。");
            var path = await _settingsStore.ImportAssetAsync(source,
                $"{ObsOverlayServer.SixiangPortraitAssetKey(editor.Seat)}-{DateTime.UtcNow.Ticks}");
            var target = account > 0 ? _settings.Players.FirstOrDefault(player => player.AccountId == account)
                : _settings.Players[editor.Seat];
            if (_savingChanges || target?.AccountId != account || target.SixiangPortrait.Path != existingPath)
            {
                PlayerInputStatusText.Text = "上传期间选手或立绘发生变化，请重新选择立绘。";
                return;
            }
            target.SixiangPortrait.Path = path;
            await PublishSixiangPortraitAsync(target);
        }
        catch (Exception error)
        {
            PlayerInputStatusText.Text = "上传立绘失败：" + error.Message;
        }
    }

    private async void EditSixiangPortrait_Click(object sender, RoutedEventArgs e)
    {
        if (!UsesSixiangPortrait || _savingChanges || sender is not Button { DataContext: PlayerEditorViewModel editor } button) return;
        var clear = Equals(button.Tag, "clear");
        if (!clear && !IsSixiang) return;
        var player = _settings.Players[editor.Seat];
        if (clear) player.SixiangPortrait.Clear();
        else player.SixiangPortrait.ResetTransform();
        await PublishSixiangPortraitAsync(player);
    }

    private void SixiangNumbers_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUi || SixiangPrimaryBox.SelectedValue is not SixiangNumber primary ||
            SixiangSecondaryBox.SelectedValue is not SixiangNumber secondary) return;
        _settings.SixiangPrimary = primary;
        _settings.SixiangSecondary = secondary;
        RefreshAll();
        SaveRefresh();
    }

    private void UpdateSixiangControls(LiveDisplayState display)
    {
        SixiangControls.Visibility = IsSixiang ? Visibility.Visible : Visibility.Collapsed;
        EventFrameControls.Visibility = UsesSixiangPortrait ? Visibility.Collapsed : Visibility.Visible;
        if (!IsSixiang) return;
        ShowTotalCheckBox.Visibility = Visibility.Collapsed;
        OverlayStyleStatusText.Text = display.Players.Count == 4
            ? _sixiangError ?? _scoreDeltaSaveErrors.GetValueOrDefault(4) ?? "四象战 · 四人选手框"
            : "请在「观战登录」选择四人对局。";
    }

    private void RecordSixiangPoints(BroadcastObserveState observe)
    {
        if (!IsSixiang || !observe.Ended || observe.Players.Count != 4 ||
            _settings.IsSettlementApplied(observe.GameUuid)) return;
        try
        {
            _sixiangLedger.Record(_scoreDeltaContestByGame.GetValueOrDefault(observe.GameUuid, _settings.ContestId), observe);
            _sixiangError = observe.Players.Any(player => player.AccountId <= 0)
                ? "缺少选手账号，本半庄精算点未入账。" : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            _sixiangError = "四象战精算点保存失败。";
        }
    }

    private Dictionary<long, decimal> GetSixiangPrior(LiveDisplayState display)
    {
        try
        {
            var contest = ResolveScoreDeltaContest(display, _sixiangLedger);
            var adjustments = _settings.SixiangPointAdjustments.GetValueOrDefault(contest);
            var legacyFinal = display.Ended && _settings.IsSettlementApplied(display.GameUuid)
                ? ReversalConditionCalculator.CalculatePoints(display.Players.OrderBy(player => player.Seat)
                    .Select(player => player.ApiScore ?? player.Score).ToArray())
                : null;
            return display.Players.Where(player => player.AccountId > 0).ToDictionary(player => player.AccountId, player =>
            {
                var baseline = adjustments is not null && adjustments.TryGetValue(player.AccountId, out var adjusted)
                    ? adjusted : player.TotalPoints - (legacyFinal?[player.Seat] ?? 0m);
                return baseline + _sixiangLedger.Total(contest, player.AccountId, display.GameUuid);
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            _sixiangError = "四象战精算点读取失败。";
            return [];
        }
    }

    private void UpdateSixiangPriorEditor(PlayerEditorViewModel editor, LiveDisplayState display,
        DisplayPlayerState player, IReadOnlyDictionary<long, decimal> previous)
    {
        editor.SixiangPriorVisibility = IsSixiang && display.Players.Count == 4 && UsesSixiangNumber(SixiangNumber.TotalPoints)
            ? Visibility.Visible : Visibility.Collapsed;
        editor.CanEditSixiangPrior = previous.TryGetValue(player.AccountId, out var prior);
        if (!editor.CanEditSixiangPrior)
        {
            editor.SixiangPrior = "—";
            return;
        }
        var key = (ResolveScoreDeltaContest(display, _sixiangLedger), player.AccountId);
        editor.SixiangPrior = _sixiangDrafts.TryGetValue(key, out var draft) ? draft.Text : FormatSigned(prior);
    }

    private void StageSixiangPrior(PlayerEditorViewModel editor)
    {
        if (!IsSixiang || !editor.CanEditSixiangPrior) return;
        var display = _reducer.Current;
        var player = display.Players.FirstOrDefault(item => item.Seat == editor.Seat);
        if (player is null || player.AccountId <= 0) return;
        var contest = ResolveScoreDeltaContest(display, _sixiangLedger);
        var key = (contest, player.AccountId);
        var recorded = _sixiangDrafts.TryGetValue(key, out var draft) ? draft.Recorded
            : _sixiangLedger.Total(contest, player.AccountId, display.GameUuid);
        _sixiangDrafts[key] = (editor.SixiangPrior, recorded);
    }

    private void ApplySixiangDrafts(V27Settings candidate)
    {
        foreach (var (key, draft) in _sixiangDrafts)
        {
            if (!TryParseDecimal(draft.Text, out var prior))
                throw new InvalidDataException("此前累计精算点格式不正确。");
            if (!candidate.SixiangPointAdjustments.TryGetValue(key.Contest, out var accounts))
                candidate.SixiangPointAdjustments[key.Contest] = accounts = [];
            accounts[key.Account] = Math.Round(prior, 1) - draft.Recorded;
        }
    }
}

public sealed class SixiangPortraitEditor : INotifyPropertyChanged
{
    private SixiangPortraitSettings _transform = new();
    private bool _visible;
    private bool _transformVisible;

    public event PropertyChangedEventHandler? PropertyChanged;
    internal event Action<SixiangPortraitSettings>? TransformEdited;

    public Visibility Visibility => _visible ? Visibility.Visible : Visibility.Collapsed;
    public Visibility AvatarVisibility => _visible ? Visibility.Collapsed : Visibility.Visible;
    public Visibility TransformVisibility => _transformVisible ? Visibility.Visible : Visibility.Collapsed;
    public ImageSource? Preview { get; private set; }
    public string PreviewHint => PreviewPath is null ? "未上传" : "无法预览";
    internal string? PreviewPath { get; private set; }
    internal long PreviewVersion { get; private set; }

    public double Scale { get => _transform.Scale; set => SetValue(nameof(Scale), value); }
    public double PosX { get => _transform.PosX; set => SetValue(nameof(PosX), value); }
    public double PosY { get => _transform.PosY; set => SetValue(nameof(PosY), value); }
    public string ScaleText => Scale.ToString("0.00", CultureInfo.InvariantCulture) + "x";
    public string PosXText => FormatOffset(PosX);
    public string PosYText => FormatOffset(PosY);

    private static string FormatOffset(double value) =>
        value.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + "%";

    internal void ShowFor(bool visible, bool transformVisible)
    {
        if (_visible != visible)
        {
            _visible = visible;
            Notify(nameof(Visibility), nameof(AvatarVisibility));
        }
        if (_transformVisible != transformVisible)
        {
            _transformVisible = transformVisible;
            Notify(nameof(TransformVisibility));
        }
    }

    internal void SetPreview(string? path, long version, ImageSource? image)
    {
        PreviewPath = path;
        PreviewVersion = version;
        Preview = image;
        Notify(nameof(Preview), nameof(PreviewHint));
    }

    internal void SetTransform(SixiangPortraitSettings settings)
    {
        if (_transform.Scale == settings.Scale && _transform.PosX == settings.PosX && _transform.PosY == settings.PosY) return;
        _transform = settings.Clone();
        Notify(nameof(Scale), nameof(PosX), nameof(PosY), nameof(ScaleText), nameof(PosXText), nameof(PosYText));
    }

    private void SetValue(string property, double value)
    {
        switch (property)
        {
            case nameof(Scale) when Scale != value: _transform.Scale = value; break;
            case nameof(PosX) when PosX != value: _transform.PosX = value; break;
            case nameof(PosY) when PosY != value: _transform.PosY = value; break;
            default: return;
        }
        _transform.Normalize();
        Notify(property, property + "Text");
        TransformEdited?.Invoke(_transform);
    }

    private void Notify(params string[] properties)
    {
        foreach (var property in properties)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}
