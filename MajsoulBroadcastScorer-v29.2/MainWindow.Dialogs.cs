using System.Windows;
using System.Windows.Controls;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private bool _isAuthenticated;
    private bool _closingToolWindows;
    private bool _previewExpanded;
    private Task? _previewInitialization;

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _previewInitialization ??= InitializePreviewAsync();
        await _previewInitialization;
    }

    private void WorkspaceTab_Click(object sender, RoutedEventArgs e)
    {
        if (_previewExpanded) SetPreviewExpanded(false);
        if (sender != ObserveTab) PasswordInput.Clear();
        if (sender == PlayersTab) ShowCards();
    }

    private void ExpandPreview_Click(object sender, RoutedEventArgs e) =>
        SetPreviewExpanded(!_previewExpanded);

    private void SetPreviewExpanded(bool expanded)
    {
        _previewExpanded = expanded;
        WorkspacePages.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        FeedPanel.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumn(PreviewContent, expanded ? 0 : 1);
        Grid.SetColumnSpan(PreviewContent, expanded ? 2 : 1);
        PreviewContent.Margin = new Thickness(expanded ? 0 : 16, 0, 0, 0);
        ExpandPreviewButton.Content = expanded ? "还原" : "放大";
    }

    private void OpenPlayerDetails_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PlayerEditorViewModel editor }) return;
        DetailsHeading.Text = $"{editor.SeatLabel} · 选手设置";
        DetailsEditor.ContentTemplate = (DataTemplate)FindResource("PlayerDetailsTemplate");
        DetailsEditor.Content = editor;
        LiveWorkspace.Visibility = Visibility.Collapsed;
        DetailsPage.Visibility = Visibility.Visible;
        DetailsPage.ScrollToTop();
    }

    private void BackToPlayers_Click(object sender, RoutedEventArgs e) => ShowCards();

    private void ShowCards()
    {
        DetailsPage.Visibility = Visibility.Collapsed;
        DetailsEditor.Content = null;
        LiveWorkspace.Visibility = Visibility.Visible;
    }

    private void ToggleReversal_Click(object sender, RoutedEventArgs e) => UpdateReversalVisibility();

    private void UpdateReversalVisibility()
    {
        var visible = ShowReversalOptions.IsChecked == true;
        if (!visible)
        {
            if (OverlayStyleComboBox.SelectedItem == LegacyReversalItem)
                OverlayStyleComboBox.SelectedValue = "选手卡";
            else if (OverlayStyleComboBox.SelectedItem == SixiangReversalItem)
                OverlayStyleComboBox.SelectedValue = SixiangStyleName;
        }
        LegacyReversalItem.Visibility = SixiangReversalItem.Visibility =
            visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetAuthenticationState(bool authenticated)
    {
        _isAuthenticated = authenticated;
        if (!authenticated)
        {
            _contestGames.Clear();
            AccountStatusText.Text = "雀魂账号：未登录";
        }
        CredentialsPanel.Visibility = LoginButton.Visibility = authenticated ? Visibility.Collapsed : Visibility.Visible;
        LogoutButton.Visibility = authenticated ? Visibility.Visible : Visibility.Collapsed;
        LoginRequiredText.Visibility = authenticated ? Visibility.Collapsed : Visibility.Visible;
        UpdateConnectionIndicator();
        UpdateControlButtons();
    }

    private void ContestGameSelection_Changed(object sender, SelectionChangedEventArgs e) =>
        UpdateControlButtons();

    private void CloseToolWindows()
    {
        _closingToolWindows = true;
        PasswordInput.Clear();
        if (PreviewWebView.CoreWebView2 is { } core)
            core.WebMessageReceived -= PreviewWebMessageReceived;
        PreviewWebView.Dispose();
    }
}
