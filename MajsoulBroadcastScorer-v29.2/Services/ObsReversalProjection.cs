using MajsoulBroadcastScorer.Core.V27;

namespace MajsoulBroadcastScorer.V27.Services;

internal static class ObsReversalProjection
{
    public static ObsSelectedReversalState? Create(LiveDisplayState display, int selectedSeat,
        ReversalTargetMode targetMode, IReadOnlyDictionary<long, decimal>? sixiangPrior = null)
    {
        if (display.Players.Count != 4) return null;
        if (sixiangPrior is not null && display.Players.Any(player => player.AccountId > 0 &&
            !sixiangPrior.ContainsKey(player.AccountId))) return null;

        var officialFinal = sixiangPrior is not null && display.Ended;
        var inputs = display.Players.OrderBy(player => player.Seat)
            .Select(player => new ReversalPlayerInput(
                player.Seat,
                player.Wind,
                officialFinal ? player.ApiScore ?? player.Score : player.Score,
                sixiangPrior is not null && player.AccountId > 0 ? sixiangPrior[player.AccountId] : player.TotalPoints))
            .ToArray();
        try
        {
            var calculated = ReversalConditionCalculator.AnalyzeSelected(inputs, display.Honba,
                officialFinal ? 0 : display.RiichiSticks, selectedSeat, targetMode);
            return new ObsSelectedReversalState(
                calculated.Seat,
                calculated.Rank,
                inputs.Single(player => player.Seat == calculated.Seat).PreviousPoints,
                calculated.CurrentPoints,
                calculated.ProjectedTotalPoints,
                calculated.GapToTarget,
                calculated.TargetSeat,
                calculated.TargetSeat is null
                    ? targetMode == ReversalTargetMode.TopTwo ? "保持前二" : "保持一位"
                    : targetMode switch
                    {
                        ReversalTargetMode.TopTwo => "逆转前二",
                        ReversalTargetMode.FirstPlace => "逆转一位",
                        _ => "逆转上一位"
                    },
                calculated.DirectRon?.Display,
                calculated.OtherRon?.Display,
                calculated.Tsumo?.Display,
                calculated.SixYakumanInsufficient,
                calculated.OpponentThresholds.Select(item => new ObsOpponentThresholdState(
                    item.OpponentSeat,
                    item.DropByRon is null
                        ? "-"
                        : calculated.TargetSeat is null && targetMode == ReversalTargetMode.TopTwo
                            ? $"{item.DropByRon.Display} 掉出前二"
                            : $"{item.DropByRon.Display} 掉至{Math.Min(4, calculated.Rank + 1)}位",
                    calculated.TargetSeat is null
                        ? targetMode == ReversalTargetMode.TopTwo
                            ? "任意和牌保持前二"
                            : "任意和牌保持一位"
                        : item.RonToTarget?.Display ?? "六倍役满仍不足")).ToArray());
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
