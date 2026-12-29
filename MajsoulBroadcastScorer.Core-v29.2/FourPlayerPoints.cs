namespace MajsoulBroadcastScorer.Core.V27;

public sealed record PlayerPoints(decimal CurrentPoints, decimal ProjectedTotalPoints);

public static class FourPlayerPoints
{
    private static readonly decimal[] Uma = [15m, 5m, -5m, -15m];

    public static decimal[] CalculatePoints(int[] scores, int riichiSticks = 0)
    {
        if (scores.Length != 4) throw new ArgumentException("精算需要四名选手。", nameof(scores));
        if (riichiSticks < 0) throw new ArgumentOutOfRangeException(nameof(riichiSticks));

        // 同点按起始座位排序，未结算的供托只加给第一名。
        var order = Enumerable.Range(0, 4).OrderByDescending(seat => scores[seat]).ThenBy(seat => seat).ToArray();
        var points = new decimal[4];
        for (var rank = 0; rank < order.Length; rank++)
        {
            var seat = order[rank];
            points[seat] = (scores[seat] - 25_000m) / 1_000m + Uma[rank];
        }
        points[order[0]] += riichiSticks;
        return points;
    }

    public static IReadOnlyDictionary<int, PlayerPoints> Project(LiveDisplayState display)
    {
        var players = display.Players.OrderBy(player => player.Seat).ToArray();
        if (!players.Select(player => player.Seat).SequenceEqual([0, 1, 2, 3]) ||
            !players.Select(player => player.Wind).Order().SequenceEqual([0, 1, 2, 3]) ||
            players.Any(player => player.Score % 100 != 0) || display.Honba < 0)
            throw new ArgumentException("请核对四名选手的座位风、点数和本场数。", nameof(display));

        var points = CalculatePoints(players.Select(player => player.Score).ToArray(), display.RiichiSticks);
        return players.ToDictionary(player => player.Seat, player =>
            new PlayerPoints(points[player.Seat], player.TotalPoints + points[player.Seat]));
    }
}
