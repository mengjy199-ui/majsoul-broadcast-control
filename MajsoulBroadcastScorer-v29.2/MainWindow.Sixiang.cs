using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MajsoulBroadcastScorer.Core.V27;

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
    private bool IsSixiang => _stylePublication.PublishedStyle == OverlayLayoutStyle.SixiangCards;

    private bool UsesSixiangNumber(SixiangNumber number) =>
        _settings.SixiangPrimary == number || _settings.SixiangSecondary == number;

    private void InitializeSixiangControls()
    {
        SixiangPrimaryBox.ItemsSource = SixiangNumbers.Where(item => item.Key != SixiangNumber.Hidden);
        SixiangSecondaryBox.ItemsSource = SixiangNumbers;
        SixiangPrimaryBox.SelectedValue = _settings.SixiangPrimary;
        SixiangSecondaryBox.SelectedValue = _settings.SixiangSecondary;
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
        EventFrameControls.Visibility = IsSixiang ? Visibility.Collapsed : Visibility.Visible;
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
