using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MajsoulBroadcastScorer.Core.V27;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private async void UploadAsset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string kind) return;
        var path = PickImage();
        if (path is null) return;
        try
        {
            var relative = await _settingsStore.ImportAssetAsync(path, kind);
            switch (kind)
            {
                case "left-board": _settings.LeftBoardPath = relative; break;
                case "logo":
                    _settings.LogoPath = relative;
                    ApplyOriginalAspect(_settings.LogoLayout, relative);
                    break;
                case "bottom-left":
                    _settings.BottomLeftPath = relative;
                    ApplyOriginalAspect(_settings.BottomLeftLayout, relative);
                    break;
            }
            await SaveRefreshAsync();
        }
        catch (Exception exception) { MessageBox.Show(exception.Message, "上传素材失败"); }
    }

    private void SetCardRuleControl()
    {
        bool four = _reducer.Current.Players.Count == 4;
        CardRule.IsEnabled = four;
        CardRule.SelectedIndex = four && _settings.UseDeltaCards == false ? 1 : 0;
    }

    private void CardOptions_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUi || !IsLoaded) return;
        if (sender == CardRule) _settings.UseDeltaCards = CardRule.SelectedIndex == 0;
        _settings.CardNames = CardNames.SelectedIndex;
        RefreshAll();
        SaveRefresh();
    }

    private void CardLayout_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingUi || !IsLoaded) return;
        _settings.TeamFont = (int)TeamFont.Value;
        _settings.AvatarScale = (int)AvatarScale.Value;
        _settings.AvatarOffsetX = (int)AvatarOffsetX.Value;
        _settings.AvatarOffsetY = (int)AvatarOffsetY.Value;
        _settings.SanmaPlayerGap = (int)CardGap.Value;
        _sanmaGapChanged = true;
        UpdateObs(_reducer.Current);
    }

    private string? ResolveEventFrame() => _settings.EventFrame switch
    {
        "mint" or "frieren" => Path.Combine(AppContext.BaseDirectory, "Assets", "Overlay", _settings.EventFrame == "mint" ? "mint-avatar-frame.png" : "frieren-avatar-frame.png"),
        _ => _settingsStore.ResolveAsset(_settings.EventFrame)
    };

    private string? _frameThumbnailPath;
    private void UpdateFrameControls(LiveDisplayState display)
    {
        var path = ResolveEventFrame();
        if (_frameThumbnailPath != path)
        {
            FrameThumbnail.Source = path == null ? null : LoadBitmap(path, 96);
            _frameThumbnailPath = path;
        }
        var exceptions = display.Players.Where(player => _playerPresentationDraft.GetAvatarFrameMode(player.Seat, player.AvatarFrameMode) != AvatarFrameDisplayMode.Default)
            .Select(player => player.Nickname).ToArray();
        FrameExceptions.Text = exceptions.Length > 0 ? "单独设置：" + string.Join("、", exceptions) : "";
        FollowFrameButton.Visibility = exceptions.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void FollowFrame_Click(object sender, RoutedEventArgs e)
    {
        foreach (var player in _reducer.Current.Players)
            _playerPresentationDraft.StageAvatarFrameMode(player.Seat, AvatarFrameDisplayMode.Default);
        RefreshAll();
        UpdateConfirmChangesButton();
    }

    private async void EventFrame_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is Button { Tag: string preset }) _settings.EventFrame = preset;
            else
            {
                var dialog = new OpenFileDialog { Filter = "透明 PNG|*.png", CheckFileExists = true };
                if (dialog.ShowDialog(this) != true) return;
                if (LoadBitmap(dialog.FileName, 96) == null) throw new InvalidDataException("无法读取头像框。");
                _settings.EventFrame = await _settingsStore.ImportAssetAsync(dialog.FileName, $"event-frame-{Guid.NewGuid():N}");
            }
            await SaveRefreshAsync();
        }
        catch (Exception error) { MessageBox.Show(error.Message, "更换头像框失败"); }
    }

    private static string? PickImage()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp",
            CheckFileExists = true
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private void TextSettings_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updatingUi) return;
        _settings.Department = DepartmentTextBox.Text;
        _settings.MatchText = MatchTextBox.Text;
        SaveRefresh();
    }

    private void OverlayStyle_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUi || OverlayStyleComboBox.SelectedValue is not string)
            return;
        RefreshAll();
        SaveRefresh();
    }

    private void VerticalContent_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUi) return;
        _verticalCardPublication.Select(
            VerticalNameComboBox.SelectedValue as string == "选手姓名" ? VerticalNameContent.PlayerName : VerticalNameContent.TeamName,
            VerticalNumberComboBox.SelectedValue as string == "精算点" ? VerticalNumberContent.CalculationPoints : VerticalNumberContent.CurrentScore);
        _verticalCardPublication.Confirm(_settings);
        SaveRefresh();
    }

    private void GapSettings_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingUi)
            return;
        if (GapPlayerComboBox.SelectedValue is int seat)
            _settings.GapSelectedSeat = seat;
        _settings.GapTargetMode = (GapTargetComboBox.SelectedValue as string) switch
        {
            "逆转前二" => ReversalTargetMode.TopTwo,
            "逆转一位" => ReversalTargetMode.FirstPlace,
            _ => ReversalTargetMode.PreviousRank
        };
        SaveRefresh();
    }

    private void ShowTotal_Changed(object sender, RoutedEventArgs e)
    {
        if (_updatingUi) return;
        _settings.ShowTotalPoints = ShowTotalCheckBox.IsChecked == true;
        SaveRefresh();
    }

    private void ApiDelayText_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updatingUi || ApplyApiDelayButton is null)
            return;
        ApplyApiDelayButton.IsEnabled = true;
        ApplyApiDelayButton.Content = "应用延迟";
    }

    private async void ApplyApiDelay_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseApiDelay(ApiDelayTextBox.Text, out var delay))
        {
            MessageBox.Show("延迟时间请输入 0～30 之间的数字。", "无法应用延迟", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _settings.ApiDisplayDelaySeconds = delay;
        ApiDelayTextBox.Text = delay.ToString("0.##", CultureInfo.CurrentCulture);
        ApplyApiDelayButton.IsEnabled = false;
        ApplyApiDelayButton.Content = "延迟已应用";
        ApplyReadyApiStates();
        await SaveRefreshAsync();
    }

    private static bool TryParseApiDelay(string text, out double delay)
    {
        var parsed = double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out delay) ||
                     double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out delay);
        return parsed && double.IsFinite(delay) && delay is >= 0 and <= 30;
    }

    private void LayoutText_Changed(object sender, RoutedEventArgs e)
    {
        if (_updatingUi || LogoX is null) return;
        if (TryReadLayout(LogoX, LogoY, LogoW, LogoH, LogoLock, _settings.LogoLayout) |
            TryReadLayout(BottomX, BottomY, BottomW, BottomH, BottomLock, _settings.BottomLeftLayout))
            SaveRefresh();
    }

    private void LeftBoardFocus_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingUi || LeftBoardFocusXValue is null)
            return;
        _settings.LeftBoardFocusX = LeftBoardFocusXSlider.Value;
        _settings.LeftBoardFocusY = LeftBoardFocusYSlider.Value;
        UpdateLeftBoardFocusLabels();
        UpdateObs(_reducer.Current);
    }

    private void LeftBoardFocus_Commit(object sender, RoutedEventArgs e)
    {
        if (_updatingUi)
            return;
        SaveRefresh();
    }

    private void ResetAssetPosition_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string kind })
            return;
        switch (kind)
        {
            case "logo":
                _settings.ResetLogoPosition();
                WriteLayoutControls();
                break;
            case "bottom-left":
                _settings.ResetBottomLeftPosition();
                WriteLayoutControls();
                break;
            case "left-board":
                _settings.ResetLeftBoardFocus();
                WriteLeftBoardFocusControls();
                break;
            default:
                return;
        }
        SaveRefresh();
    }

    private static bool TryReadLayout(TextBox x, TextBox y, TextBox width, TextBox height, CheckBox locked, AssetLayout target)
    {
        if (!double.TryParse(x.Text, out var nextX) || !double.TryParse(y.Text, out var nextY) ||
            !double.TryParse(width.Text, out var nextWidth) || !double.TryParse(height.Text, out var nextHeight) ||
            !double.IsFinite(nextX) || !double.IsFinite(nextY) || !double.IsFinite(nextWidth) || !double.IsFinite(nextHeight))
            return false;
        var lockRatio = locked.IsChecked == true;
        if (lockRatio && target.Width > 0 && target.Height > 0)
        {
            var ratio = target.Width / target.Height;
            if (nextWidth != target.Width && nextHeight == target.Height)
                nextHeight = nextWidth / ratio;
            else if (nextHeight != target.Height && nextWidth == target.Width)
                nextWidth = nextHeight * ratio;
        }
        var changed = target.X != nextX || target.Y != nextY || target.Width != nextWidth || target.Height != nextHeight || target.LockAspectRatio != lockRatio;
        if (!changed) return false;
        target.X = nextX;
        target.Y = nextY;
        target.Width = nextWidth;
        target.Height = nextHeight;
        target.LockAspectRatio = lockRatio;
        target.Clamp(1920, 1080);
        return true;
    }

    private void ApplyOriginalAspect(AssetLayout layout, string relativePath)
    {
        if (!layout.LockAspectRatio || LoadBitmap(_settingsStore.ResolveAsset(relativePath)) is not { } bitmap || bitmap.PixelHeight == 0)
            return;
        layout.Height = layout.Width * bitmap.PixelHeight / bitmap.PixelWidth;
        layout.Clamp(1920, 1080);
        WriteLayoutControls();
    }

    private void WriteLayoutControls()
    {
        _updatingUi = true;
        WriteLayout(_settings.LogoLayout, LogoX, LogoY, LogoW, LogoH, LogoLock);
        WriteLayout(_settings.BottomLeftLayout, BottomX, BottomY, BottomW, BottomH, BottomLock);
        _updatingUi = false;
    }

    private void WriteLeftBoardFocusControls()
    {
        _updatingUi = true;
        LeftBoardFocusXSlider.Value = _settings.LeftBoardFocusX;
        LeftBoardFocusYSlider.Value = _settings.LeftBoardFocusY;
        UpdateLeftBoardFocusLabels();
        _updatingUi = false;
    }

    private void UpdateLeftBoardFocusLabels()
    {
        LeftBoardFocusXValue.Text = $"{LeftBoardFocusXSlider.Value:0}%";
        LeftBoardFocusYValue.Text = $"{LeftBoardFocusYSlider.Value:0}%";
    }

    private static void WriteLayout(AssetLayout layout, TextBox x, TextBox y, TextBox width, TextBox height, CheckBox locked)
    {
        x.Text = Math.Round(layout.X).ToString(CultureInfo.InvariantCulture);
        y.Text = Math.Round(layout.Y).ToString(CultureInfo.InvariantCulture);
        width.Text = Math.Round(layout.Width).ToString(CultureInfo.InvariantCulture);
        height.Text = Math.Round(layout.Height).ToString(CultureInfo.InvariantCulture);
        locked.IsChecked = layout.LockAspectRatio;
    }

    private void UpdateAssetLabels()
    {
        LeftBoardStatus.Text = _settingsStore.ResolveAsset(_settings.LeftBoardPath) is null ? "未上传" : "已上传";
        LogoStatus.Text = _settingsStore.ResolveAsset(_settings.LogoPath) is null ? "未上传" : "已上传";
        BottomLeftStatus.Text = _settingsStore.ResolveAsset(_settings.BottomLeftPath) is null ? "未上传" : "已上传";
    }
}
