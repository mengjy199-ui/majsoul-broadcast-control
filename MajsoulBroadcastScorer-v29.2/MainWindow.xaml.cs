using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow : Window
{
    private readonly SettingsStore _settingsStore;
    private readonly BroadcastApiClient _apiClient;
    private readonly ObsOverlayServer _obsServer;
    private readonly BackendProcessManager _backendManager;
    private V27Settings _settings;
    private bool _savingChanges;
    private DateTimeOffset? _lastManualSaveAt;
    private readonly OverlayStylePublication _stylePublication;
    private readonly VerticalCardPublication _verticalCardPublication;
    private readonly LiveStateReducer _reducer;
    private readonly LiveStateReducer _reportReducer;
    private readonly TotalPointsDraft _totalPointsDraft;
    private readonly PlayerPresentationDraft _playerPresentationDraft = new();
    private readonly MatchScoreReportRecorder _scoreReportRecorder;
    private readonly ObservableCollection<PlayerEditorViewModel> _playerEditors = [];
    private readonly ObservableCollection<ContestGameOption> _contestGames = [];
    private readonly DelayedStateQueue<BroadcastApiState> _apiStateQueue = new();
    private readonly DispatcherTimer _apiDelayTimer;
    private readonly CancellationTokenSource _apiUiLifetime = new();
    private readonly string?[] _rawScoreInputs = new string?[4];
    private readonly string?[] _rawTotalInputs = new string?[4];
    private readonly string?[] _avatarPreviewKeys = new string?[4];
    private bool _apiConnectionAvailable;
    private string _latestApiStatus = "观战 API 未连接";
    private DateTimeOffset? _lastApiReceivedAt;
    private DateTimeOffset? _lastPublishedAt;
    private string? _calculationKey;
    private IReadOnlyDictionary<int, ReversalPlayerResult> _calculationCache =
        new Dictionary<int, ReversalPlayerResult>();
    private bool _updatingUi;
    private bool _controlAvailable;
    private bool _controlProbeStarted;
    private int _controlGeneration;
    private bool _controlBusy;

    public MainWindow(
        SettingsStore settingsStore,
        V27Settings settings,
        BroadcastApiClient apiClient,
        ObsOverlayServer obsServer,
        BackendProcessManager backendManager)
    {
        _settingsStore = settingsStore;
        _settings = settings;
        _settings.Normalize();
        _settings.MigrateCards();
        if (_settings.OverlayStyle == OverlayLayoutStyle.HorizontalPlayers)
            _settings.OverlayStyle = OverlayLayoutStyle.VerticalAvatar;
        foreach (var player in _settings.Players)
            player.AvatarMode = AvatarDisplayMode.Image;
        _stylePublication = new OverlayStylePublication(_settings.OverlayStyle);
        _verticalCardPublication = new VerticalCardPublication(_settings);
        _apiClient = apiClient;
        _obsServer = obsServer;
        _backendManager = backendManager;
        _reducer = new LiveStateReducer(_settings);
        _reportReducer = new LiveStateReducer(_settings);
        _totalPointsDraft = new TotalPointsDraft(_settings);
        _scoreReportRecorder = new MatchScoreReportRecorder(Path.Combine(AppContext.BaseDirectory, "reports"));
        _apiDelayTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _apiDelayTimer.Tick += ApiDelayTimer_Tick;

        InitializeComponent();
        for (var seat = 0; seat < 4; seat++)
            _playerEditors.Add(new PlayerEditorViewModel(seat, PlayerEditorChanged));
        PlayerEditorsControl.ItemsSource = _playerEditors;
        ContestGamesList.ItemsSource = _contestGames;
        RoundRecordsList.ItemsSource = _roundReportRows;
        InitializeControls();

        _apiClient.StatusChanged += ApiClient_StatusChanged;
        _apiClient.StateChanged += ApiClient_StateChanged;
        _apiClient.AuthChanged += ApiClient_AuthChanged;
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        Closed += MainWindow_Closed;
        _apiDelayTimer.Start();
        RefreshAll();
    }

    private void InitializeControls()
    {
        _updatingUi = true;
        DepartmentTextBox.Text = _settings.Department;
        MatchTextBox.Text = _settings.MatchText;
        AccountNameTextBox.Text = _settings.AccountName;
        ContestIdTextBox.Text = _settings.ContestId;
        BackendStatusText.Text = "观战后台：" + _backendManager.Status;
        ApiDelayTextBox.Text = _settings.ApiDisplayDelaySeconds.ToString("0.##", CultureInfo.CurrentCulture);
        ShowReversalOptions.IsChecked = _settings.OverlayStyle is OverlayLayoutStyle.GapConditions or OverlayLayoutStyle.SixiangReversal;
        UpdateReversalVisibility();
        UpdateDeskSyncWindow();
        SetAuthenticationState(false);
        OverlayStyleComboBox.SelectedValue = _settings.OverlayStyle switch
        {
            OverlayLayoutStyle.GapConditions => "逆转分析",
            OverlayLayoutStyle.SixiangCards => SixiangStyleName,
            OverlayLayoutStyle.SixiangReversal => SixiangReversalStyleName,
            _ => "选手卡"
        };
        InitializeSixiangControls();
        CardNames.SelectedIndex = Math.Clamp(_settings.CardNames, 0, 2);
        SetCardRuleControl();
        CardGap.Value = _settings.SanmaPlayerGap;
        TeamFont.Value = _settings.TeamFont;
        AvatarScale.Value = _settings.AvatarScale;
        AvatarOffsetX.Value = _settings.AvatarOffsetX;
        AvatarOffsetY.Value = _settings.AvatarOffsetY;
        GapTargetComboBox.SelectedValue = _settings.GapTargetMode switch
        {
            ReversalTargetMode.TopTwo => "逆转前二",
            ReversalTargetMode.FirstPlace => "逆转一位",
            _ => "逆转上一位"
        };
        ShowTotalCheckBox.IsChecked = _settings.ShowTotalPoints;

        VerticalNameComboBox.SelectedValue = _verticalCardPublication.Preview.Name == VerticalNameContent.TeamName ? "所属队伍" : "选手姓名";
        VerticalNumberComboBox.SelectedValue = _verticalCardPublication.Preview.Number == VerticalNumberContent.CurrentScore ? "当前分数（持有点数）" : "精算点";
        WriteLeftBoardFocusControls();
        WriteLayoutControls();
        UpdateConfirmChangesButton();
        _updatingUi = false;
        UpdateStyleControls();
        UpdateControlButtons();
    }

    private void RefreshAll()
    {
        if (IsRehearsing) return;
        _reducer.UpdateSettings(_settings);
        var display = _reducer.Current;
        var style = OverlayStyleComboBox.SelectedValue switch
        {
            "逆转分析" => OverlayLayoutStyle.GapConditions,
            SixiangStyleName => OverlayLayoutStyle.SixiangCards,
            SixiangReversalStyleName => OverlayLayoutStyle.SixiangReversal,
            _ => _settings.CardStyle(display.Players.Count)
        };
        _stylePublication.Select(style);
        _stylePublication.Confirm();
        _settings.OverlayStyle = style;
        _updatingUi = true;
        SetCardRuleControl();
        _updatingUi = false;
        UpdateFrameControls(display);
        UpdateStatusOnly(display);
        UpdateGapPlayerOptions(display);
        UpdatePlayerEditors(display);
        UpdateAssetLabels();
        UpdateStyleControls();
        UpdateReportStatus();
        UpdateCumulativeSettlement(display);
        UpdateScoreDeltaControls(display);
        UpdateSixiangControls(display);
        UpdateObs(display);
    }

    private void UpdateConnectionIndicator()
    {
        var connected = _apiConnectionAvailable && _isAuthenticated;
        ApiStatusText.Text = connected ? "已连接" : "未连接";
        ConnectionIndicator.Fill = connected
            ? System.Windows.Media.Brushes.LimeGreen
            : System.Windows.Media.Brushes.IndianRed;
    }

    private void UpdateStatusOnly(LiveDisplayState display)
    {
        var scoreUpdate = display.LastScoreUpdateUnixMs > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(display.LastScoreUpdateUnixMs).LocalDateTime.ToString("HH:mm:ss")
            : "等待变化";
        UpdateConnectionIndicator();
        ApiDataStatusText.Text = display.IsObserving
            ? $"数据：{display.RoundLabel}　{display.Honba} 本场　{display.RiichiSticks} 供托　" +
              $"{(display.Ended ? "半庄已结束" : "进行中")}　分数更新 {scoreUpdate}"
            : "数据：尚未收到有效观战画面，继续保留最后一次选手资料";
        ApiDelayStatusText.Text =
            $"OBS 额外延迟 {_settings.ApiDisplayDelaySeconds:0.##} 秒　待播 {_apiStateQueue.Count} 条" +
            (_apiStateQueue.DroppedCount > 0 ? $"　已丢弃过旧数据 {_apiStateQueue.DroppedCount} 条" : string.Empty) +
            $"　收包 {FormatTime(_lastApiReceivedAt)}　播出 {FormatTime(_lastPublishedAt)}";
        ObsStatusText.Text = ObsOverlayServer.OverlayUrl;
    }

    private void UpdateStyleControls()
    {
        var previewStyle = _stylePublication.PreviewStyle;
        VerticalMatchSettingsGroup.Visibility = previewStyle == OverlayLayoutStyle.VerticalMatch ? Visibility.Visible : Visibility.Collapsed;
        GapSettingsGroup.Visibility = previewStyle is OverlayLayoutStyle.GapConditions or OverlayLayoutStyle.SixiangReversal
            ? Visibility.Visible
            : Visibility.Collapsed;
        EventCopyGroup.Visibility = Visibility.Collapsed;
        LiveAssetsGroup.Visibility = Visibility.Collapsed;
        OverlayStyleStatusText.Text = previewStyle switch
        {
            OverlayLayoutStyle.GapConditions => "逆转分析 · 四人对局",
            OverlayLayoutStyle.SixiangReversal => "四象战·逆转分析 · 四人对局",
            _ => $"选手卡 · {_reducer.Current.Players.Count} 人"
        };
    }



    private void UpdateGapPlayerOptions(LiveDisplayState display)
    {
        var expected = display.Players.OrderBy(player => player.Seat)
            .Select(player => (player.Seat, Text: $"{player.Nickname}（位置 {player.Seat + 1}）"))
            .ToArray();
        var current = GapPlayerComboBox.Items.OfType<ComboBoxItem>()
            .Select(item => (Seat: item.Tag is int seat ? seat : -1, Text: item.Content?.ToString() ?? string.Empty))
            .ToArray();
        _updatingUi = true;
        if (!current.SequenceEqual(expected))
        {
            GapPlayerComboBox.Items.Clear();
            foreach (var player in expected)
            {
                GapPlayerComboBox.Items.Add(new ComboBoxItem { Content = player.Text, Tag = player.Seat });
            }
        }
        GapPlayerComboBox.SelectedValue = _settings.GapSelectedSeat;
        _updatingUi = false;
    }

    private async void SaveRefresh() => await SaveRefreshAsync();

    private async Task SaveRefreshAsync()
    {
        try
        {
            await _settingsStore.SaveAsync(_settings);
            if (!Dispatcher.CheckAccess())
                await Dispatcher.InvokeAsync(RefreshAll);
            else
                RefreshAll();
        }
        catch (Exception exception)
        {
            if (!Dispatcher.CheckAccess())
                await Dispatcher.InvokeAsync(() => PlayerInputStatusText.Text = "设置保存失败：" + exception.Message);
            else
                PlayerInputStatusText.Text = "设置保存失败：" + exception.Message;
        }
    }

    private static string FormatSigned(decimal value) =>
        value.ToString(value >= 0 ? "+0.0" : "0.0", CultureInfo.InvariantCulture);

    private static string FormatTime(DateTimeOffset? value) => value?.ToString("HH:mm:ss") ?? "--:--:--";

    private static bool TryParseDecimal(string value, out decimal result) =>
        decimal.TryParse(value.Trim().Replace("pt", string.Empty, StringComparison.OrdinalIgnoreCase),
            NumberStyles.Number | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out result);
}

public sealed record ContestGameOption(string Uuid, string Label);
