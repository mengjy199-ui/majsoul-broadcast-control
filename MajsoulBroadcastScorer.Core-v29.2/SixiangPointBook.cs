namespace MajsoulBroadcastScorer.Core.V27;

public sealed class SixiangPointBook(string? path)
{
    private readonly ScoreDeltaLedger _ledger = new(path, 4, calculationPoints: true);

    public static bool Supports(OverlayLayoutStyle style) =>
        style is OverlayLayoutStyle.SixiangCards or OverlayLayoutStyle.SixiangReversal;

    public bool Record(OverlayLayoutStyle style, string contest, BroadcastObserveState observe) =>
        Supports(style) && Record(contest, observe);

    internal bool Record(string contest, BroadcastObserveState observe) => _ledger.Record(contest, observe);

    public string GetContest(string gameUuid, string fallback) => _ledger.GetContest(gameUuid, fallback);

    public decimal RecordedPrior(string contest, long accountId, string gameUuid) =>
        _ledger.Total(contest, accountId, gameUuid);

    public Dictionary<long, decimal> GetPrior(LiveDisplayState display, string contest, V27Settings settings)
    {
        var adjustments = settings.SixiangPointAdjustments.GetValueOrDefault(contest);
        return display.Players.Where(player => player.AccountId > 0)
            .ToDictionary(player => player.AccountId, player =>
                RecordedPrior(contest, player.AccountId, display.GameUuid) +
                (adjustments?.GetValueOrDefault(player.AccountId) ?? 0m));
    }

    public static void SetManualPrior(V27Settings settings, string contest, long accountId, decimal prior, decimal recorded)
    {
        if (!settings.SixiangPointAdjustments.TryGetValue(contest, out var accounts) || accounts is null)
            settings.SixiangPointAdjustments[contest] = accounts = [];
        accounts[accountId] = Math.Round(prior, 1) - recorded;
    }
}
