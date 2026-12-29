using System.IO;
using System.Text.Json;
using System.Windows;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private readonly SixiangOverlaySyncClient _deskSync = new();
    private readonly HashSet<string> _deskAutomaticAttempts = new(StringComparer.Ordinal);
    private SixiangDeskSyncWindow? _deskSyncWindow;
    private BroadcastObserveState? _deskLatestFinal;
    private readonly Queue<BroadcastObserveState> _deskPendingFinals = new();
    private CancellationTokenSource? _deskWriteCancellation;
    private bool _deskBusy;
    private string? _deskStatus;

    private void OpenDeskSync_Click(object sender, RoutedEventArgs e)
    {
        if (_deskSyncWindow is { } existing)
        {
            existing.Activate();
            return;
        }
        var dialog = new SixiangDeskSyncWindow(_settings.SixiangDeskSync, SaveDeskOptionsAsync, TestDeskAsync,
            kind => SyncDeskAsync(kind, _deskLatestFinal)) { Owner = this };
        _deskSyncWindow = dialog;
        dialog.Closed += (_, _) => _deskSyncWindow = null;
        UpdateDeskSyncWindow();
        dialog.Show();
    }

    private void ObserveDeskSettlement(BroadcastObserveState observe)
    {
        if (!observe.Ended)
        {
            if (_deskLatestFinal?.GameUuid != observe.GameUuid) _deskLatestFinal = null;
            return;
        }
        if (observe.Players.Count != 4 || !BroadcastApiProtocol.TryGetFinalScores(observe, out _)) return;
        var final = new BroadcastObserveState
        {
            GameUuid = observe.GameUuid, Ended = true, Players = observe.Players, FinalRanking = observe.FinalRanking
        };
        _deskLatestFinal = final;

        var options = _settings.SixiangDeskSync;
        if (IsRehearsing || !options.Enabled || !options.AutoSyncOnSettlement ||
            options.SyncedGameUuids.Contains(observe.GameUuid) || _deskAutomaticAttempts.Contains(observe.GameUuid) ||
            _deskPendingFinals.Any(pending => pending.GameUuid == observe.GameUuid))
            return;
        if (observe.Players.Any(player => player.AccountId <= 0))
        {
            SetDeskStatus("终局已收到，等待选手账号齐全后自动同步。");
            return;
        }
        _deskPendingFinals.Enqueue(final);
        StartPendingDeskSettlement();
    }

    private void StartPendingDeskSettlement()
    {
        if (_deskBusy || _closingToolWindows || IsRehearsing) return;
        var options = _settings.SixiangDeskSync;
        if (!options.Enabled || !options.AutoSyncOnSettlement)
        {
            _deskPendingFinals.Clear();
            return;
        }
        while (_deskPendingFinals.TryDequeue(out var final))
        {
            if (options.SyncedGameUuids.Contains(final.GameUuid) || _deskAutomaticAttempts.Contains(final.GameUuid)) continue;
            _ = SyncDeskAsync(SixiangDeskWrite.AutomaticSettlement, final);
            break;
        }
    }

    private async Task SaveDeskOptionsAsync(SixiangDeskSyncSettings draft)
    {
        if (_deskBusy || _closingToolWindows) return;
        if (IsRehearsing || _savingChanges)
        {
            SetDeskStatus(IsRehearsing ? "请退出赛前彩排后再保存。" : "选手资料正在保存，请稍后重试。");
            return;
        }
        if (!SixiangOverlaySyncClient.TryEndpoint(draft.BaseUrl, out _))
        {
            SetDeskStatus("请输入本机 HTTP 地址，例如 http://127.0.0.1:8765。");
            return;
        }

        var previous = _settings.SixiangDeskSync;
        _deskBusy = true;
        _settings.SixiangDeskSync = draft with { SyncedGameUuids = previous.SyncedGameUuids };
        SetDeskStatus("正在保存同步设置…");
        try
        {
            await _settingsStore.SaveAsync(_settings);
            SetDeskStatus(draft.Enabled ? "已保存。手动同步和终局自动同步使用当前槽位。" : "导播台同步已关闭。");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            _settings.SixiangDeskSync = previous;
            SetDeskStatus("同步设置未能保存，请检查配置目录后重试。");
        }
        finally { EndDeskOperation(); }
    }

    private async Task TestDeskAsync(string address)
    {
        if (_deskBusy || _closingToolWindows) return;
        _deskBusy = true;
        SetDeskStatus("正在测试连接…");
        try
        {
            var result = await _deskSync.TestAsync(address, _apiUiLifetime.Token);
            SetDeskStatus(result.Message);
        }
        finally { EndDeskOperation(); }
    }

    private async Task SyncDeskAsync(SixiangDeskWrite kind, BroadcastObserveState? final)
    {
        if (_deskBusy || _closingToolWindows) return;
        if (IsRehearsing)
        {
            SetDeskStatus("赛前彩排期间禁止同步导播台。");
            return;
        }
        var options = _settings.SixiangDeskSync;
        if (!options.Enabled) return;
        _deskBusy = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_apiUiLifetime.Token);
        _deskWriteCancellation = cancellation;
        SetDeskStatus("正在同步导播台…");
        try
        {
            var frame = kind == SixiangDeskWrite.Live ? CurrentDeskScores() : FinalDeskScores(final);
            if (kind == SixiangDeskWrite.AutomaticSettlement) _deskAutomaticAttempts.Add(frame.GameUuid);
            var result = await _deskSync.WriteAsync(options, frame, kind, IsRehearsing, cancellation.Token);
            if (result.Succeeded && kind != SixiangDeskWrite.Live)
                await SaveDeskReceiptAsync(frame.GameUuid, options.TargetGameIndex);
            SetDeskStatus(result.Succeeded ? $"{DateTime.Now:HH:mm:ss} · {result.Message}" : result.Message);
        }
        catch (InvalidDataException error) { SetDeskStatus(error.Message); }
        catch (OperationCanceledException) when (_apiUiLifetime.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException or OverflowException)
        {
            SetDeskStatus("无法读取或计算四象战精算点，请核对本地账本与选手分数。");
        }
        finally
        {
            _deskWriteCancellation = null;
            EndDeskOperation();
        }
    }

    private SixiangDeskScoreFrame CurrentDeskScores()
    {
        var display = _reducer.Current;
        if (display.Players.Count != 4 || string.IsNullOrEmpty(display.GameUuid))
            throw new InvalidDataException("请先观战一场有效的四人对局。");
        return SixiangDeskScores.Live(display, _sixiangPointBook.GetPrior(display, ResolveSixiangContest(display), _settings));
    }

    private SixiangDeskScoreFrame FinalDeskScores(BroadcastObserveState? final)
    {
        if (final is null) throw new InvalidDataException("尚未收到完整的四人半庄终局。");
        var contest = ResolveSixiangContest(final.GameUuid);
        var prior = _sixiangPointBook.GetPrior(final.Players.Select(player => player.AccountId), final.GameUuid, contest, _settings);
        return SixiangDeskScores.Settlement(final, player =>
            _settings.Players.FirstOrDefault(slot => slot.AccountId == player.AccountId &&
                slot.NameLocked && !string.IsNullOrWhiteSpace(slot.ManualName))?.ManualName ?? player.Nickname, prior);
    }

    private async Task SaveDeskReceiptAsync(string gameUuid, int slot)
    {
        // A manual-confirm save can replace the settings object. Apply the receipt to the resulting instance.
        while (_savingChanges || IsRehearsing)
            await Task.Delay(100, _apiUiLifetime.Token);
        _apiUiLifetime.Token.ThrowIfCancellationRequested();
        _settings.SixiangDeskSync = _settings.SixiangDeskSync.MarkSynced(gameUuid, slot);
        try { await _settingsStore.SaveAsync(_settings); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new InvalidDataException("导播台已接收终局，本地同步记录保存失败。", error);
        }
    }

    private void EndDeskOperation()
    {
        _deskBusy = false;
        UpdateDeskSyncWindow();
        StartPendingDeskSettlement();
    }

    private void SetDeskStatus(string message)
    {
        _deskStatus = message;
        UpdateDeskSyncWindow();
    }

    private void UpdateDeskSyncWindow()
    {
        var options = _settings.SixiangDeskSync;
        DeskEnabledHint.Visibility = options.Enabled ? Visibility.Visible : Visibility.Collapsed;
        _deskSyncWindow?.UpdateState(options, _deskStatus ??
            (options.Enabled ? "等待手动同步或四人终局。" : "同步已关闭。启用并保存后可推送。"), _deskBusy, IsRehearsing);
    }

    private void DeskSyncRehearsalChanged(bool active)
    {
        if (active) _deskWriteCancellation?.Cancel();
        UpdateDeskSyncWindow();
        if (!active) StartPendingDeskSettlement();
    }
}
