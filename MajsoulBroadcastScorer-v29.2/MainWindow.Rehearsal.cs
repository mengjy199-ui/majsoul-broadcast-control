using System.Windows;
using System.Windows.Threading;
using MajsoulBroadcastScorer.Core.V27;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private const int RehearsalLiveBufferLimit = 128;
    private readonly Queue<(BroadcastApiState State, DateTimeOffset ReceivedAt)> _rehearsalLiveBuffer = new();
    private RehearsalWindow? _rehearsalWindow;
    private bool _resumingLive;
    private bool IsRehearsing => _rehearsalWindow is not null;

    private void OpenRehearsal_Click(object sender, RoutedEventArgs e)
    {
        if (_rehearsalWindow is { } existing)
        {
            existing.Activate();
            return;
        }
        if (_savingChanges || _controlBusy || _closingToolWindows) return;

        var session = new RehearsalSession(_settings, DateTimeOffset.UtcNow);
        var window = new RehearsalWindow(session, _settingsStore.ResolveAsset, _obsServer.PublishRehearsal)
        {
            Owner = this
        };
        _rehearsalWindow = window;
        window.Closed += RehearsalWindow_Closed;
        SetRehearsalUi(true);
        window.Show();
    }

    private void SetRehearsalUi(bool active)
    {
        RehearsalBanner.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        LiveShortcuts.IsEnabled = LiveWorkspace.IsEnabled = LiveFooter.IsEnabled = !active;
        foreach (var (key, window) in _toolWindows)
            if (key != "preview") window.IsEnabled = !active;
        DeskSyncRehearsalChanged(active);
    }

    private bool DeferLiveState(BroadcastApiState state, DateTimeOffset receivedAt)
    {
        if (!IsRehearsing && !_resumingLive) return false;
        if (_rehearsalLiveBuffer.Count == RehearsalLiveBufferLimit)
            _rehearsalLiveBuffer.Dequeue();
        _rehearsalLiveBuffer.Enqueue((state, receivedAt));
        return true;
    }

    private void RehearsalWindow_Closed(object? sender, EventArgs e)
    {
        _rehearsalWindow = null;
        _obsServer.EndRehearsal();
        if (_closingToolWindows)
        {
            _rehearsalLiveBuffer.Clear();
            return;
        }
        SetRehearsalUi(false);
        _resumingLive = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ResumeRehearsalLiveBuffer));
    }

    private void ResumeRehearsalLiveBuffer()
    {
        if (_closingToolWindows || IsRehearsing) return;
        _resumingLive = false;
        while (_rehearsalLiveBuffer.TryDequeue(out var item))
            ProcessApiState(item.State, item.ReceivedAt);
        ApplyReadyApiStates();
    }
}
