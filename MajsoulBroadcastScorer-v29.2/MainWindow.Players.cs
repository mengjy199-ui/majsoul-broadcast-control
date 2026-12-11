using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private void UpdatePlayerEditors(LiveDisplayState display)
    {
        var scoreDeltaPlayers = IsSixiang ? 4 : ScoreDeltaPlayerCount(_stylePublication.PublishedStyle);
        var sixiangPrior = ShowsSixiangPrior && display.Players.Count == 4
            ? GetSixiangPrior(display) : [];
        var previousPoints = display.Players.Count == scoreDeltaPlayers ? GetScoreDeltaPreviousPoints(display) : [];
        if (PlayerEditorsControl.Items.Count != display.Players.Count)
            PlayerEditorsControl.ItemsSource = _playerEditors.Take(display.Players.Count).ToArray();
        foreach (var shown in display.Players)
        {
            var editor = _playerEditors[shown.Seat];
            var setting = _settings.Players[shown.Seat];
            editor.UpdateSilently(() =>
            {
                editor.Name = _playerPresentationDraft.GetName(shown.Seat, shown.Nickname);
                editor.Score = _rawScoreInputs[shown.Seat] ??
                    _playerPresentationDraft.GetScore(shown.Seat, shown.Score).ToString(CultureInfo.InvariantCulture);
                editor.Wind = WindText.FromCode(shown.Wind);
                UpdateSixiangPriorEditor(editor, display, shown, sixiangPrior);
                UpdateSixiangPortraitEditor(editor, setting.SixiangPortrait);
                if (scoreDeltaPlayers > 0)
                {
                    editor.TotalVisibility = (IsSixiang
                        ? display.Players.Count == 4 && UsesSixiangNumber(SixiangNumber.TotalDelta)
                        : shown.Seat < scoreDeltaPlayers) ? Visibility.Visible : Visibility.Collapsed;
                    UpdateScoreDeltaPriorEditor(editor, display, shown, previousPoints);
                }
                else
                {
                    editor.TotalVisibility = display.Players.Count == 4 && !UsesSixiangPortrait ? Visibility.Visible : Visibility.Collapsed;
                    editor.TotalLabel = "此前累计精算点";
                    editor.CanEditTotal = true;
                    editor.Total = _rawTotalInputs[shown.Seat] ?? FormatSigned(_totalPointsDraft.IsDirty(shown.Seat)
                        ? _totalPointsDraft.Get(shown.Seat)
                        : setting.TotalPoints);
                }
                editor.RiichiMode = setting.RiichiMode switch
                {
                    RiichiDisplayMode.ForceOn => "强制 ON",
                    RiichiDisplayMode.ForceOff => "强制 OFF",
                    _ => "自动跟随 API"
                };
                var avatarPath = _playerPresentationDraft.GetAvatarPath(shown.Seat, setting.AvatarPath);
                var resolvedAvatar = _settingsStore.ResolveAsset(avatarPath);
                var avatarPreviewKey = resolvedAvatar is null ? string.Empty : $"{resolvedAvatar}|{VersionOf(resolvedAvatar)}";
                if (_avatarPreviewKeys[shown.Seat] != avatarPreviewKey)
                {
                    _avatarPreviewKeys[shown.Seat] = avatarPreviewKey;
                    editor.AvatarPreview = LoadBitmap(resolvedAvatar, 192);
                    editor.AvatarPreviewText = resolvedAvatar is null ? "未上传" : "无法预览";
                }
                editor.AvatarStatus = _playerPresentationDraft.IsAvatarDirty(shown.Seat)
                    ? "待更新"
                    : _settingsStore.ResolveAsset(avatarPath) is null ? "未上传" : "已上传";
                var frameMode = _playerPresentationDraft.GetAvatarFrameMode(
                    shown.Seat, setting.AvatarFrameMode);
                var framePath = _playerPresentationDraft.GetAvatarFramePath(
                    shown.Seat, setting.AvatarFramePath);
                editor.AvatarFrameMode = frameMode switch
                {
                    AvatarFrameDisplayMode.Custom => "自定义头像框",
                    AvatarFrameDisplayMode.Hidden => "隐藏头像框",
                    _ => "跟随赛事头像框"
                };
                editor.AvatarFrameStatus = _playerPresentationDraft.IsAvatarFrameDirty(shown.Seat)
                    ? "待更新"
                    : frameMode != AvatarFrameDisplayMode.Custom
                        ? frameMode == AvatarFrameDisplayMode.Hidden ? "已隐藏" : "默认"
                        : _settingsStore.ResolveAsset(framePath) is null ? "未上传" : "已上传";
                editor.TeamName = _playerPresentationDraft.GetTeamName(shown.Seat, shown.TeamName);
                editor.TeamSource = _playerPresentationDraft.IsTeamNameDirty(shown.Seat)
                    ? _playerPresentationDraft.IsTeamRestorePending(shown.Seat) ? "待恢复 API" : "待更新"
                    : setting.TeamNameLocked ? "手动锁定" : string.IsNullOrWhiteSpace(shown.TeamName) ? "API 暂无队伍" : "API";
                editor.NameSource = _playerPresentationDraft.IsNameDirty(shown.Seat)
                    ? _playerPresentationDraft.IsNameRestorePending(shown.Seat) ? "待恢复 API" : "待更新"
                    : setting.NameLocked ? "手动" : "API";
                editor.ScoreSource = _playerPresentationDraft.IsScoreDirty(shown.Seat)
                    ? _playerPresentationDraft.IsScoreRestorePending(shown.Seat) ? "待恢复 API" : "待更新"
                    : setting.ScoreLocked ? "手动锁定（API不会更新）" : "API";
                editor.WindSource = setting.WindLocked ? "手动" : "API";
            });
        }
    }

    private void PlayerEditorChanged(PlayerEditorViewModel editor, string propertyName)
    {
        if (_updatingUi)
            return;
        var setting = _settings.Players[editor.Seat];
        switch (propertyName)
        {
            case nameof(PlayerEditorViewModel.Name):
                _playerPresentationDraft.StageName(editor.Seat, editor.Name);
                UpdateConfirmChangesButton();
                return;
            case nameof(PlayerEditorViewModel.Score):
                _rawScoreInputs[editor.Seat] = editor.Score;
                if (int.TryParse(editor.Score, out var score))
                    _playerPresentationDraft.StageScore(editor.Seat, score);
                UpdateConfirmChangesButton();
                UpdateInputStatus();
                return;
            case nameof(PlayerEditorViewModel.Wind):
                setting.WindLocked = true;
                setting.ManualWind = WindText.ToCode(editor.Wind);
                break;
            case nameof(PlayerEditorViewModel.SixiangPrior):
                StageSixiangPrior(editor);
                UpdateConfirmChangesButton();
                return;
            case nameof(PlayerEditorViewModel.Total):
                if (IsSixiang || ScoreDeltaPlayerCount(_stylePublication.PublishedStyle) > 0)
                    StageScoreDeltaPrior(editor);
                else
                {
                    _rawTotalInputs[editor.Seat] = editor.Total;
                    if (TryParseDecimal(editor.Total, out var total))
                        _totalPointsDraft.Set(editor.Seat, total);
                }
                UpdateConfirmChangesButton();
                UpdateInputStatus();
                return;
            case nameof(PlayerEditorViewModel.RiichiMode):
                setting.RiichiMode = editor.RiichiMode switch
                {
                    "强制 ON" => RiichiDisplayMode.ForceOn,
                    "强制 OFF" => RiichiDisplayMode.ForceOff,
                    _ => RiichiDisplayMode.Auto
                };
                break;
            case nameof(PlayerEditorViewModel.AvatarFrameMode):
                _playerPresentationDraft.StageAvatarFrameMode(editor.Seat, editor.AvatarFrameMode switch
                {
                    "自定义头像框" => AvatarFrameDisplayMode.Custom,
                    "隐藏头像框" => AvatarFrameDisplayMode.Hidden,
                    _ => AvatarFrameDisplayMode.Default
                });
                UpdateConfirmChangesButton();
                return;
            case nameof(PlayerEditorViewModel.TeamName):
                _playerPresentationDraft.StageTeamName(editor.Seat, editor.TeamName);
                UpdateConfirmChangesButton();
                return;
            default:
                return;
        }
        SaveRefresh();
    }

    private async void ConfirmChanges_Click(object sender, RoutedEventArgs e)
    {
        if (_savingChanges) return;
        var invalidScoreSeat = Enumerable.Range(0, 4)
            .FirstOrDefault(seat => _rawScoreInputs[seat] is not null && !int.TryParse(_rawScoreInputs[seat], out _), -1);
        if (invalidScoreSeat >= 0)
        {
            PlayerInputStatusText.Text = $"位置 {invalidScoreSeat + 1} 的分数不是有效整数，请修正后再确认。";
            return;
        }
        var invalidTotalSeat = Enumerable.Range(0, 4)
            .FirstOrDefault(seat => _rawTotalInputs[seat] is not null && !TryParseDecimal(_rawTotalInputs[seat]!, out _), -1);
        if (invalidTotalSeat >= 0)
        {
            PlayerInputStatusText.Text = $"位置 {invalidTotalSeat + 1} 的累计精算点格式不正确，请修正后再确认。";
            return;
        }
        if (!HasPendingChanges()) return;
        _savingChanges = true;
        SetManualEditingEnabled(false);
        UpdateConfirmChangesButton();
        try
        {
            var saved = await ManualChangeCommitter.SaveAsync(_settings, _playerPresentationDraft,
                _totalPointsDraft, SaveManualSettingsAsync);
            _settings = saved;
            Array.Fill(_rawScoreInputs, null);
            Array.Fill(_rawTotalInputs, null);
            _scoreDeltaPriorDrafts.Clear();
            _sixiangDrafts.Clear();
            _reducer.UpdateSettings(_settings);
            _reportReducer.UpdateSettings(_settings);
            _lastManualSaveAt = DateTimeOffset.Now;
            PlayerInputStatusText.Text = string.Empty;
            try
            {
                _scoreReportRecorder.Observe(_reportReducer.Current, "人工确认", DateTimeOffset.Now);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _roundReportError = "修改已保存，分数报告写入失败：" + exception.Message;
            }
            RefreshAll();
        }
        catch (Exception exception)
        {
            PlayerInputStatusText.Text = "保存失败，修改已保留，可再次确认：" + exception.Message;
        }
        finally
        {
            _savingChanges = false;
            SetManualEditingEnabled(true);
            UpdateConfirmChangesButton();
        }
    }

    private void SetManualEditingEnabled(bool enabled)
    {
        MainContentRoot.IsEnabled = enabled;
        foreach (var pair in _toolWindows)
            if (pair.Key != "preview") pair.Value.IsEnabled = enabled;
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_savingChanges)
        {
            e.Cancel = true;
            PlayerInputStatusText.Text = "正在保存修改，请稍候再退出。";
            return;
        }
        _closingToolWindows = true;
    }

    private bool HasPendingChanges() =>
        _playerPresentationDraft.HasPendingChanges || _totalPointsDraft.HasPendingChanges ||
        _rawScoreInputs.Any(value => value is not null) || _rawTotalInputs.Any(value => value is not null) ||
        _scoreDeltaPriorDrafts.Count > 0 || _sixiangDrafts.Count > 0;

    private void UpdateConfirmChangesButton()
    {
        if (ConfirmChangesButton is null) return;
        ConfirmChangesButton.IsEnabled = HasPendingChanges() && !_savingChanges;
        ConfirmChangesButton.Content = _savingChanges ? "保存中…" : "确认修改";
        ChangeStatusText.Text = _savingChanges ? "正在保存选手资料与累计分数…"
            : HasPendingChanges() ? "有待确认修改。"
            : _lastManualSaveAt is { } saved ? $"修改已保存并同步 · {saved:HH:mm:ss}"
            : "暂无待确认修改";
    }

    private void UpdateInputStatus()
    {
        var invalidScore = Enumerable.Range(0, 4)
            .FirstOrDefault(seat => _rawScoreInputs[seat] is not null && !int.TryParse(_rawScoreInputs[seat], out _), -1);
        if (invalidScore >= 0)
        {
            PlayerInputStatusText.Text = $"位置 {invalidScore + 1} 的分数不是有效整数。当前输入会保留，但不会播出。";
            return;
        }
        var invalidTotal = Enumerable.Range(0, 4)
            .FirstOrDefault(seat => _rawTotalInputs[seat] is not null && !TryParseDecimal(_rawTotalInputs[seat]!, out _), -1);
        PlayerInputStatusText.Text = invalidTotal >= 0
            ? $"位置 {invalidTotal + 1} 的 START 精算点格式不正确。当前输入会保留，但不会播出。"
            : _scoreDeltaPriorDrafts.Values.Any(draft => !TryParseDecimal(draft.Text, out _))
                ? "此前累计得失分格式不正确。请输入数字，例如 -5 或 +12.5。"
            : string.Empty;
    }

    private void StageProjectedTotals_Click(object sender, RoutedEventArgs e)
    {
        var display = _reducer.Current;
        if (UsesSixiangPortrait || ScoreDeltaPlayerCount(_stylePublication.PublishedStyle) > 0 || display.Players.Count == 3)
            return;
        if (!display.Ended)
        {
            CumulativeSettlementHintText.Text = "本半庄尚未结束，暂不能累计。";
            return;
        }
        if (_settings.IsSettlementApplied(display.GameUuid))
        {
            CumulativeSettlementHintText.Text = "本半庄已经计入累计，不能重复相加。";
            return;
        }
        if (_totalPointsDraft.SourceSettlementGameUuid is { } pendingGameUuid &&
            !string.Equals(pendingGameUuid, display.GameUuid, StringComparison.Ordinal))
        {
            CumulativeSettlementHintText.Text = "上一半庄结果尚未确认，请先点击“确认修改”。";
            return;
        }
        try
        {
            var projectedTotals = ObsOverlayProjection.CalculateReversalResults(display)
                .ToDictionary(item => item.Key, item => item.Value.ProjectedTotalPoints);
            _totalPointsDraft.SetAll(projectedTotals, display.GameUuid);
            Array.Fill(_rawTotalInputs, null);
            UpdatePlayerEditors(display);
            UpdateConfirmChangesButton();
            UpdateCumulativeSettlement(display);
        }
        catch (ArgumentException)
        {
            MessageBox.Show(
                "请先确认四名选手的座位风和当前分数，再填入下一场累计。",
                "无法计算累计精算点",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void UpdateCumulativeSettlement(LiveDisplayState display)
    {
        if (StageProjectedTotalsButton is null || CumulativeSettlementHintText is null)
            return;
        StageProjectedTotalsButton.IsEnabled = false;
        if (UsesSixiangPortrait)
        {
            StageProjectedTotalsButton.Content = "四象战自动累计";
            CumulativeSettlementHintText.Text = _sixiangError ?? "收到有效四人终局后，精算点与得失分自动入账。";
            return;
        }
        if (ScoreDeltaPlayerCount(_stylePublication.PublishedStyle) > 0 || display.Players.Count == 3)
        {
            StageProjectedTotalsButton.Content = "得失分自动累计";
            CumulativeSettlementHintText.Text = "收到三人桌终局后，程序按大会和雀魂账号自动累计得失分。";
            return;
        }
        if (!display.IsObserving || string.IsNullOrWhiteSpace(display.GameUuid))
        {
            StageProjectedTotalsButton.Content = "等待开始观战";
            CumulativeSettlementHintText.Text = "开始观战后，半庄结束时会在这里显示可累计结果。";
            return;
        }
        if (!display.Ended)
        {
            StageProjectedTotalsButton.Content = "等待半庄结束";
            CumulativeSettlementHintText.Text = "本半庄尚未结束，暂不能累计；同一半庄只计算一次。";
            return;
        }
        if (_settings.IsSettlementApplied(display.GameUuid))
        {
            StageProjectedTotalsButton.Content = "本半庄已累计";
            CumulativeSettlementHintText.Text = "本半庄已经计入累计，不能重复相加。如需更正，可在选手卡中手动修改后确认。";
            return;
        }
        if (_totalPointsDraft.SourceSettlementGameUuid is { } pendingGameUuid)
        {
            StageProjectedTotalsButton.Content = string.Equals(pendingGameUuid, display.GameUuid, StringComparison.Ordinal)
                ? "已填入，等待确认"
                : "请先确认上一半庄";
            CumulativeSettlementHintText.Text = string.Equals(pendingGameUuid, display.GameUuid, StringComparison.Ordinal)
                ? "本半庄结果已经填入，请点击“确认修改”完成累计。"
                : "上一半庄结果尚未确认，请先点击“确认修改”。";
            return;
        }

        var results = GetCachedReversalResults(display);
        if (results.Count != 4)
        {
            StageProjectedTotalsButton.Content = "等待完整终局数据";
            CumulativeSettlementHintText.Text = "半庄已结束，等待四名选手的座位风和最终分数。";
            return;
        }

        StageProjectedTotalsButton.IsEnabled = true;
        StageProjectedTotalsButton.Content = "填入本半庄累计结果";
        CumulativeSettlementHintText.Text = "本半庄只会累计一次：" + Environment.NewLine +
            string.Join(Environment.NewLine, display.Players.OrderBy(player => player.Seat).Select(player =>
            {
                var result = results[player.Seat];
                var name = string.IsNullOrWhiteSpace(player.Nickname)
                    ? $"选手 {player.Seat + 1}"
                    : player.Nickname;
                return $"{name}：本半庄 {FormatSigned(result.CurrentPoints)}，累计后 {FormatSigned(result.ProjectedTotalPoints)}";
            }));
    }

    private void RestoreApi_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PlayerEditorViewModel editor } button)
            return;
        switch (button.Tag as string)
        {
            case "name":
                _playerPresentationDraft.StageRestoreName(editor.Seat);
                UpdatePlayerEditors(_reducer.Current);
                UpdateConfirmChangesButton();
                return;
            case "score":
                _rawScoreInputs[editor.Seat] = null;
                _playerPresentationDraft.StageRestoreScore(editor.Seat);
                UpdatePlayerEditors(_reducer.Current);
                UpdateConfirmChangesButton();
                return;
            case "team":
                _playerPresentationDraft.StageRestoreTeam(editor.Seat);
                UpdatePlayerEditors(_reducer.Current);
                UpdateConfirmChangesButton();
                return;
            case "wind":
                _settings.Players[editor.Seat].WindLocked = false;
                break;
        }
        SaveRefresh();
    }

    private async void UploadAvatar_Click(object sender, RoutedEventArgs e) => await UploadPlayerImageAsync(sender, frame: false);

    private async void UploadAvatarFrame_Click(object sender, RoutedEventArgs e) => await UploadPlayerImageAsync(sender, frame: true);

    private async Task UploadPlayerImageAsync(object sender, bool frame)
    {
        if (UsesSixiangPortrait || _savingChanges || sender is not Button { DataContext: PlayerEditorViewModel editor }) return;
        var account = _settings.Players[editor.Seat].AccountId;
        var initialPath = PathFor(_settings.Players[editor.Seat]);
        var path = PickImage();
        if (path is null) return;
        try
        {
            var assetKey = $"{(frame ? "avatar-frame" : "avatar")}-{editor.Seat}-{DateTime.UtcNow.Ticks}";
            var pendingPath = await _settingsStore.ImportAssetAsync(path, assetKey);
            var target = account > 0 ? _settings.Players.FirstOrDefault(player => player.AccountId == account)
                : _settings.Players[editor.Seat];
            if (_closingToolWindows) return;
            if (_savingChanges || UsesSixiangPortrait || target is null || target.AccountId != account || PathFor(target) != initialPath)
            {
                PlayerInputStatusText.Text = "上传期间选手或素材发生变化，请重新选择图片。";
                return;
            }
            if (frame)
            {
                _playerPresentationDraft.StageAvatarFramePath(target.Seat, pendingPath);
                _playerPresentationDraft.StageAvatarFrameMode(target.Seat, AvatarFrameDisplayMode.Custom);
            }
            else
            {
                _playerPresentationDraft.StageAvatarPath(target.Seat, pendingPath);
                _playerPresentationDraft.StageAvatarMode(target.Seat, AvatarDisplayMode.Image);
            }
            UpdatePlayerEditors(_reducer.Current);
            UpdateConfirmChangesButton();
        }
        catch (Exception exception) { MessageBox.Show(exception.Message, frame ? "上传头像框失败" : "上传头像失败"); }
        return;

        string PathFor(PlayerSlotSettings player) => frame
            ? _playerPresentationDraft.GetAvatarFramePath(player.Seat, player.AvatarFramePath)
            : _playerPresentationDraft.GetAvatarPath(player.Seat, player.AvatarPath);
    }
}
