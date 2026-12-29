using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private CancellationTokenSource? _delayedStart;

    private void ApiClient_StatusChanged(object? sender, string status)
    {
        var connected = _apiClient.IsConnected;
        DispatchApi(() => ApplyApiConnectionStatus(status, connected));
    }

    private void ApplyApiConnectionStatus(string status, bool connected)
    {
        if (_closingToolWindows) return;
        if (_apiConnectionAvailable != connected)
        {
            _controlGeneration++;
            if (!connected) _apiStateQueue.Clear();
        }
        _latestApiStatus = status;
        _apiConnectionAvailable = connected;
        _reducer.SetConnection(_apiConnectionAvailable, status);
        UpdateStatusOnly(_reducer.Current);
        if (!_apiConnectionAvailable)
        {
            _controlAvailable = false;
            _controlProbeStarted = false;
            SetAuthenticationState(false);
        }
        else if (!_controlProbeStarted)
        {
            _ = ProbeBackendControlAsync();
        }
    }

    private void ApiClient_AuthChanged(object? sender, BroadcastAuthState auth) => DispatchApi(() =>
    {
        if (_closingToolWindows) return;
        AccountStatusText.Text = auth.Account is null
            ? $"雀魂账号：未登录（连接 {auth.Connection}）"
            : $"雀魂账号：{auth.Account.Nickname}（ID {auth.Account.AccountId}）";
        SetAuthenticationState(_apiConnectionAvailable && auth.Account is not null && auth.Connection == "connected");
    });

    private void ApiClient_StateChanged(object? sender, BroadcastApiState state)
    {
        var receivedAt = DateTimeOffset.UtcNow;
        DispatchApi(() => ProcessApiState(state, receivedAt));
    }

    private void DispatchApi(Action action)
    {
        var cancellationToken = _apiUiLifetime.Token;
        try
        {
            Dispatcher.Invoke(action, DispatcherPriority.Normal, cancellationToken);
        }
        catch (OperationCanceledException) { }
    }

    private void ProcessApiState(BroadcastApiState state, DateTimeOffset receivedAt)
    {
        if (_closingToolWindows || DeferLiveState(state, receivedAt)) return;
        _lastApiReceivedAt = receivedAt.ToLocalTime();
        ObserveRoundDetails(state);
        try
        {
            if (_reportReducer.Apply(state))
            {
                if (state.Observe is { } observe)
                {
                    RecordScoreDeltaResult(observe);
                    RecordSixiangPoints(observe);
                    ObserveDeskSettlement(observe);
                }
                var timestamp = state.ServerTime > 0
                    ? DateTimeOffset.FromUnixTimeMilliseconds(state.ServerTime)
                    : DateTimeOffset.Now;
                _scoreReportRecorder.Observe(
                    _reportReducer.Current,
                    "API",
                    timestamp,
                    state.Observe?.Ended == true);
            }
        }
        catch (InvalidDataException)
        {
            // 无效原始快照不进入正式报告，延迟播出侧会显示具体冻结原因。
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ReportStatusText.Text = "报告写入失败：" + exception.Message;
        }
        var incomingGameUuid = state.Observe?.GameUuid;
        _apiStateQueue.ChangeScope(incomingGameUuid);
        _apiStateQueue.Enqueue(state, receivedAt);
        if (!ApplyReadyApiStates())
            UpdateStatusOnly(_reducer.Current);
    }

    private void ApiDelayTimer_Tick(object? sender, EventArgs e) => ApplyReadyApiStates();

    private bool ApplyReadyApiStates()
    {
        if (_savingChanges || IsRehearsing || _resumingLive)
            return false;
        var ready = _apiStateQueue.DrainReady(
            DateTimeOffset.UtcNow,
            TimeSpan.FromSeconds(_settings.ApiDisplayDelaySeconds));
        if (ready.Count == 0)
            return false;

        var bindingsChanged = false;
        foreach (var state in ready)
        {
            var beforeBindings = _settings.Players
                .Select(AccountBindingSnapshot.From)
                .ToArray();
            try
            {
                if (_reducer.Apply(state, bindPlayerAccounts: true))
                {
                    var currentSeatByAccount = _settings.Players
                        .Where(player => player.AccountId > 0)
                        .ToDictionary(player => player.AccountId, player => player.Seat);
                    var seatMoves = beforeBindings
                        .Where(player => player.AccountId > 0 &&
                            currentSeatByAccount.TryGetValue(player.AccountId, out var seat) &&
                            seat != player.Seat)
                        .ToDictionary(
                            player => player.Seat,
                            player => currentSeatByAccount[player.AccountId]);
                    var departed = beforeBindings.Where(player => player.AccountId > 0
                        ? !currentSeatByAccount.ContainsKey(player.AccountId)
                        : seatMoves.ContainsValue(player.Seat)).Select(player => player.Seat).ToHashSet();
                    if (seatMoves.Count > 0 || departed.Count > 0)
                    {
                        var hadSettlement = _totalPointsDraft.SourceSettlementGameUuid is not null;
                        _totalPointsDraft.Rebind(seatMoves, departed);
                        _playerPresentationDraft.Rebind(seatMoves, departed);
                        ReorderSeatInputs(_rawTotalInputs, seatMoves, departed);
                        if (hadSettlement && _totalPointsDraft.SourceSettlementGameUuid is null)
                            Array.Fill(_rawTotalInputs, null);
                        ReorderSeatInputs(_rawScoreInputs, seatMoves, departed);
                        Array.Fill(_avatarPreviewKeys, null);
                        UpdateConfirmChangesButton();
                    }
                    bindingsChanged |= !beforeBindings.SequenceEqual(_settings.Players
                        .Select(AccountBindingSnapshot.From));
                }
            }
            catch (InvalidDataException exception)
            {
                _reducer.SetConnection(true, "收到无效快照，已冻结最后数据：" + exception.Message);
            }
        }

        _reducer.SetConnection(_apiConnectionAvailable, _latestApiStatus);

        _lastPublishedAt = DateTimeOffset.Now;
        RefreshAll();
        if (bindingsChanged)
            _ = SaveRefreshAsync();
        return true;
    }

    private static void ReorderSeatInputs(string?[] values, IReadOnlyDictionary<int, int> seatMoves, IReadOnlySet<int> departed)
    {
        var previous = (string?[])values.Clone();
        Array.Fill(values, null);
        for (var oldSeat = 0; oldSeat < values.Length; oldSeat++)
        {
            if (departed.Contains(oldSeat)) continue;
            var newSeat = seatMoves.TryGetValue(oldSeat, out var movedSeat) ? movedSeat : oldSeat;
            values[newSeat] = previous[oldSeat];
        }
    }

    private sealed record AccountBindingSnapshot(
        int Seat,
        long AccountId,
        decimal TotalPoints,
        bool NameLocked,
        string ManualName,
        AvatarDisplayMode AvatarMode,
        string AvatarPath,
        AvatarFrameDisplayMode AvatarFrameMode,
        string AvatarFramePath,
        SixiangPortraitSettings SixiangPortrait,
        bool TeamNameLocked,
        string TeamName)
    {
        public static AccountBindingSnapshot From(PlayerSlotSettings player) => new(
            player.Seat,
            player.AccountId,
            player.TotalPoints,
            player.NameLocked,
            player.ManualName,
            player.AvatarMode,
            player.AvatarPath,
            player.AvatarFrameMode,
            player.AvatarFramePath,
            player.SixiangPortrait.Clone(),
            player.TeamNameLocked,
            player.TeamName);
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _apiUiLifetime.Cancel();
        _deskSync.Dispose();
        CloseToolWindows();
        _apiDelayTimer.Stop();
        _apiDelayTimer.Tick -= ApiDelayTimer_Tick;
        _apiClient.StatusChanged -= ApiClient_StatusChanged;
        _apiClient.StateChanged -= ApiClient_StateChanged;
        _apiClient.AuthChanged -= ApiClient_AuthChanged;
        _apiStateQueue.Clear();
        try { _scoreReportRecorder.Dispose(); } catch (IOException) { }
        try { _roundReportRecorder.Dispose(); } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    private async Task ProbeBackendControlAsync()
    {
        var generation = _controlGeneration;
        _controlProbeStarted = true;
        BackendStatusText.Text = "观战后台：正在确认统一控制通道…";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        try
        {
            var reply = await _apiClient.SendControlAsync("host.status", cancellationToken: timeout.Token);
            if (_closingToolWindows || generation != _controlGeneration) return;
            _controlAvailable = reply.Ok;
            BackendStatusText.Text = reply.Ok
                ? "观战后台：统一控制已就绪"
                : "观战后台：数据可读，控制不可用（" + (reply.Error ?? "未知原因") + "）";
        }
        catch (Exception exception)
        {
            if (_closingToolWindows || generation != _controlGeneration) return;
            _controlAvailable = false;
            BackendStatusText.Text = "观战后台：数据可读，控制不可用（" + FriendlyControlError(exception) + "）";
        }
        UpdateControlButtons();
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        var accountName = AccountNameTextBox.Text.Trim();
        var password = PasswordInput.Password;
        if (accountName.Length == 0 || password.Length == 0)
        {
            ControlStatusText.Text = "请输入账号和密码。";
            return;
        }
        await RunControlActionAsync("正在登录…", async () =>
        {
            await SendCurrentControlAsync("auth.login", new { accountName, password });
            _settings.AccountName = accountName;
            SetAuthenticationState(true);
            PasswordInput.Clear();
            await _settingsStore.SaveAsync(_settings);
            ControlStatusText.Text = "登录成功。";
        });
    }

    private async void Logout_Click(object sender, RoutedEventArgs e) =>
        await RunControlActionAsync("正在退出登录…", async () =>
        {
            await SendCurrentControlAsync("auth.logout");
            SetAuthenticationState(false);
            PasswordInput.Clear();
            ControlStatusText.Text = "已退出登录。";
        });

    private async void FetchGames_Click(object sender, RoutedEventArgs e)
    {
        if (!_isAuthenticated)
        {
            ControlStatusText.Text = "请先登录，再输入大会 ID 获取对局。";
            return;
        }
        if (!int.TryParse(ContestIdTextBox.Text.Trim(), out var contestId) || contestId <= 0)
        {
            ControlStatusText.Text = "请输入有效的大会 ID。";
            return;
        }
        await RunControlActionAsync("正在获取观战列表…", async () =>
        {
            var reply = await SendCurrentControlAsync("contest.fetch", new { contestId });
            _contestGames.Clear();
            var overview = RequiredControlProperty(reply, "overview");
            var realtime = overview.TryGetProperty("realtimeObserve", out var realtimeValue) && realtimeValue.ValueKind == JsonValueKind.True;
            if (overview.TryGetProperty("games", out var games) && games.ValueKind == JsonValueKind.Array)
            {
                foreach (var game in games.EnumerateArray())
                {
                    var uuid = game.TryGetProperty("uuid", out var uuidValue) ? uuidValue.GetString() ?? string.Empty : string.Empty;
                    if (uuid.Length == 0) continue;
                    var names = game.TryGetProperty("players", out var players) && players.ValueKind == JsonValueKind.Array
                        ? string.Join(" / ", players.EnumerateArray().Select(PlayerNameFromGame).Where(name => name.Length > 0))
                        : "参赛选手待定";
                    var start = game.TryGetProperty("startTime", out var startValue) && startValue.TryGetInt64(out var seconds)
                        ? DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime.ToString("MM-dd HH:mm")
                        : "时间未知";
                    _contestGames.Add(new ContestGameOption(uuid, $"{start}　{names}"));
                }
            }
            _settings.ContestId = contestId.ToString(CultureInfo.InvariantCulture);
            await _settingsStore.SaveAsync(_settings);
            ObserveModeComboBox.Items.OfType<ComboBoxItem>()
                .First(item => Equals(item.Tag, "realtime")).IsEnabled = realtime;
            if (!realtime && ObserveModeComboBox.SelectedIndex == 1)
                ObserveModeComboBox.SelectedIndex = 0;
            ControlStatusText.Text = _contestGames.Count == 0
                ? "当前没有正在进行的对局。"
                : $"已找到 {_contestGames.Count} 场对局，请选择后开始观战。";
            ContestGamesList.SelectedIndex = _contestGames.Count > 0 ? 0 : -1;
        });
    }

    private async void StartObserve_Click(object sender, RoutedEventArgs e)
    {
        if (!_isAuthenticated)
        {
            ControlStatusText.Text = "请先登录并获取对局，再开始观战。";
            return;
        }
        if (ContestGamesList.SelectedItem is not ContestGameOption game)
        {
            ControlStatusText.Text = "请先选择一场对局。";
            return;
        }
        var mode = (ObserveModeComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "delayed";
        await RunControlActionAsync("正在进入观战…", async () =>
        {
            var request = new ObservationRequest(game.Uuid, mode);
            if (mode == "delayed")
                await StartDelayedObservationAsync(request);
            else
            {
                await SendCurrentControlAsync("observe.start", request);
                ControlStatusText.Text = "已开始实时观战。";
            }
        });
    }

    private async Task StartDelayedObservationAsync(ObservationRequest request)
    {
        var generation = _controlGeneration;
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(_apiUiLifetime.Token);
        _delayedStart = waiting;
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        void ShowElapsed(object? sender, EventArgs args) =>
            ControlStatusText.Text = $"等待延迟观战数据 · {elapsed.Elapsed:mm\\:ss}\n开局后可能需等约 5 分钟，无需重复操作。";

        timer.Tick += ShowElapsed;
        ShowElapsed(null, EventArgs.Empty);
        CancelWaitButton.Visibility = Visibility.Visible;
        timer.Start();
        try
        {
            await SendCurrentControlAsync("observe.start", request, waiting.Token);
            waiting.Token.ThrowIfCancellationRequested();
            ControlStatusText.Text = "已开始延迟观战。";
            return;
        }
        catch (OperationCanceledException) when (!_closingToolWindows && generation == _controlGeneration)
        {
            // A local cancellation alone would leave the tracker running in the backend.
        }
        finally
        {
            timer.Stop();
            timer.Tick -= ShowElapsed;
            CancelWaitButton.Visibility = Visibility.Collapsed;
            _delayedStart = null;
        }

        ControlStatusText.Text = "正在停止等待…";
        await SendCurrentControlAsync("observe.stop");
        ControlStatusText.Text = waiting.IsCancellationRequested
            ? "已取消等待，可重新选局。"
            : "已等待 6 分钟，仍未收到延迟观战数据。请刷新对局列表后重试。";
    }

    private void CancelWait_Click(object sender, RoutedEventArgs e) => _delayedStart?.Cancel();

    private async void StopObserve_Click(object sender, RoutedEventArgs e) =>
        await RunControlActionAsync("正在停止观战…", async () =>
        {
            await SendCurrentControlAsync("observe.stop");
            ControlStatusText.Text = "已停止观战，OBS 保留最后有效数据。";
        });

    private async Task RunControlActionAsync(string progress, Func<Task> action)
    {
        if (!_controlAvailable || _controlBusy)
            return;
        _controlBusy = true;
        ControlStatusText.Text = progress;
        UpdateControlButtons();
        try { await action(); }
        catch (Exception exception) { ControlStatusText.Text = FriendlyControlError(exception); }
        finally
        {
            _controlBusy = false;
            UpdateControlButtons();
        }
    }

    private void UpdateControlButtons()
    {
        if (LoginButton is null) return;
        var enabled = _apiConnectionAvailable && _controlAvailable && !_controlBusy;
        LoginButton.IsEnabled = enabled && !_isAuthenticated;
        LogoutButton.IsEnabled = enabled && _isAuthenticated;
        AccountNameTextBox.IsEnabled = enabled && !_isAuthenticated;
        PasswordInput.IsEnabled = enabled && !_isAuthenticated;
        ContestAccessPanel.IsEnabled = enabled && _isAuthenticated;
        ObserveModeComboBox.IsEnabled = !_controlBusy;
        FetchGamesButton.IsEnabled = enabled && _isAuthenticated;
        StartObserveButton.IsEnabled = enabled && _isAuthenticated && ContestGamesList.SelectedItem is ContestGameOption;
        StopObserveButton.IsEnabled = enabled && _isAuthenticated;
    }

    private async Task<ControlReply> SendCurrentControlAsync(string command, object? data = null, CancellationToken? token = null)
    {
        var generation = _controlGeneration;
        var reply = await _apiClient.SendControlAsync(command, data, token ?? _apiUiLifetime.Token);
        if (_closingToolWindows || !_apiClient.IsConnected || generation != _controlGeneration)
            throw new IOException("观战后台连接已变更，请重试。");
        EnsureControlSuccess(reply);
        return reply;
    }

    private static void EnsureControlSuccess(ControlReply reply)
    {
        if (!reply.Ok)
            throw new InvalidOperationException(reply.Error ?? "后台操作失败。");
    }

    private static JsonElement RequiredControlProperty(ControlReply reply, string name)
    {
        EnsureControlSuccess(reply);
        if (reply.Data is not { } data || !data.TryGetProperty(name, out var value))
            throw new InvalidDataException("后台返回的数据不完整。");
        return value;
    }

    private static string PlayerNameFromGame(JsonElement player) =>
        player.TryGetProperty("nickname", out var nickname) ? nickname.GetString()?.Trim() ?? string.Empty : string.Empty;

    private static string FriendlyControlError(Exception exception) => exception switch
    {
        OperationCanceledException => "观战后台响应超时，请检查后台状态后重试。",
        _ => exception.Message
    };
}
