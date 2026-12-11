using System.IO;
using MajsoulBroadcastScorer.Core.V27;

namespace MajsoulBroadcastScorer.V27.Services;

internal sealed record SixiangDeskPlayerScore(string Name, decimal Current, decimal Total);
internal sealed record SixiangDeskScoreFrame(string GameUuid, IReadOnlyList<SixiangDeskPlayerScore> Players);

internal static class SixiangDeskScores
{
    public static SixiangDeskScoreFrame Live(LiveDisplayState display, IReadOnlyDictionary<long, decimal> prior)
    {
        if (display.Players.Count != 4 || string.IsNullOrWhiteSpace(display.GameUuid))
            throw new InvalidDataException("请先观战一场有效的四人对局。");
        var players = display.Players.OrderBy(player => player.Seat).ToArray();
        var scores = players.Select(player => display.Ended ? player.ApiScore ?? player.Score : player.Score).ToArray();
        var current = ReversalConditionCalculator.CalculatePoints(scores, display.Ended ? 0 : display.RiichiSticks);
        return new(display.GameUuid, players.Select((player, seat) =>
            MakeScore(player.AccountId, player.Nickname, current[seat], prior)).ToArray());
    }

    public static SixiangDeskScoreFrame Settlement(BroadcastObserveState observe,
        Func<BroadcastPlayerState, string> name, IReadOnlyDictionary<long, decimal> prior)
    {
        if (observe.Players.Count != 4 || !BroadcastApiProtocol.TryGetFinalScores(observe, out var scores))
            throw new InvalidDataException("尚未收到完整的四人半庄终局。");
        var current = ReversalConditionCalculator.CalculatePoints(scores);
        return new(observe.GameUuid, observe.Players.OrderBy(player => player.Seat).Select(player =>
            MakeScore(player.AccountId, name(player), current[player.Seat], prior)).ToArray());
    }

    private static SixiangDeskPlayerScore MakeScore(long accountId, string name, decimal current,
        IReadOnlyDictionary<long, decimal> prior)
    {
        if (accountId <= 0 || !prior.TryGetValue(accountId, out var previous))
            throw new InvalidDataException("四象战累计精算点未就绪，请确认四位选手的账号与账本。");
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidDataException("有选手缺少昵称，请补齐后重试。");
        return new(name.Trim(), current, previous + current);
    }
}
