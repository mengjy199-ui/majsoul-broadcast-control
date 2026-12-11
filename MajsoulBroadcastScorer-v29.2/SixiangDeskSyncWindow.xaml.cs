using System.Windows;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.V27;

public partial class SixiangDeskSyncWindow : Window
{
    private readonly Func<SixiangDeskSyncSettings, Task> _save;
    private readonly Func<string, Task> _test;
    private readonly Func<SixiangDeskWrite, Task> _sync;
    private SixiangDeskSyncSettings _saved;
    private bool _initializing = true;
    private bool _busy;
    private bool _rehearsal;

    internal SixiangDeskSyncWindow(SixiangDeskSyncSettings settings, Func<SixiangDeskSyncSettings, Task> save,
        Func<string, Task> test, Func<SixiangDeskWrite, Task> sync)
    {
        _saved = settings;
        _save = save;
        _test = test;
        _sync = sync;
        InitializeComponent();
        SetInputs(settings);
    }

    private SixiangDeskSyncSettings Draft => _saved with
    {
        Enabled = EnabledBox.IsChecked == true,
        BaseUrl = AddressBox.Text.Trim(),
        TargetGameIndex = Math.Max(0, GameBox.SelectedIndex),
        AutoSyncOnSettlement = AutoBox.IsChecked == true,
        AutoAdvance = AdvanceBox.IsChecked == true
    };

    internal void UpdateState(SixiangDeskSyncSettings saved, string message, bool busy, bool rehearsal)
    {
        var dirty = Draft != _saved;
        _saved = saved;
        _busy = busy;
        _rehearsal = rehearsal;
        if (!dirty || Draft == saved) SetInputs(saved);
        StatusText.Text = rehearsal ? "赛前彩排期间禁止同步导播台。" : message;
        UpdateButtons();
    }

    private void SetInputs(SixiangDeskSyncSettings settings)
    {
        _initializing = true;
        EnabledBox.IsChecked = settings.Enabled;
        AddressBox.Text = settings.BaseUrl;
        GameBox.SelectedIndex = settings.TargetGameIndex;
        AutoBox.IsChecked = settings.AutoSyncOnSettlement;
        AdvanceBox.IsChecked = settings.AutoAdvance;
        _initializing = false;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var dirty = Draft != _saved;
        AddressBox.IsReadOnly = _busy;
        EnabledBox.IsEnabled = GameBox.IsEnabled = AutoBox.IsEnabled = AdvanceBox.IsEnabled = !_busy;
        TestButton.IsEnabled = !_busy;
        SaveButton.IsEnabled = !_busy && !_rehearsal && dirty;
        LiveButton.IsEnabled = FinalButton.IsEnabled = !_busy && !_rehearsal && !dirty && _saved.Enabled;
    }

    private void Draft_Changed(object sender, RoutedEventArgs e)
    {
        if (!_initializing) UpdateButtons();
    }

    private async void Save_Click(object sender, RoutedEventArgs e) => await _save(Draft);
    private async void Test_Click(object sender, RoutedEventArgs e) => await _test(AddressBox.Text.Trim());
    private async void SyncLive_Click(object sender, RoutedEventArgs e) => await _sync(SixiangDeskWrite.Live);
    private async void SyncFinal_Click(object sender, RoutedEventArgs e) => await _sync(SixiangDeskWrite.Settlement);
}
