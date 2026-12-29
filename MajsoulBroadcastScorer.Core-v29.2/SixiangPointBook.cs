namespace MajsoulBroadcastScorer.Core.V27;

public sealed class SixiangPointBook(string path)
{
    private readonly ScoreDeltaLedger _ledger = new(path, 4, calculationPoints: true);

    public static bool Supports(OverlayLayoutStyle style) =>
        style == OverlayLayoutStyle.SixiangCards;

    public bool Record(OverlayLayoutStyle style, string contest, BroadcastObserveState observe) =>
        Supports(style) && _ledger.Record(contest, observe);

    public string GetContest(string gameUuid, string fallback) => _ledger.GetContest(gameUuid, fallback);

    public decimal RecordedPrior(string contest, long accountId, string gameUuid) =>
        _ledger.Total(contest, accountId, gameUuid);

    public Dictionary<long, decimal> GetPrior(LiveDisplayState display, string contest, V27Settings settings)
    {
        var accounts = display.Players.Select(player => player.AccountId);
        var adjustments = settings.SixiangPointAdjustments.GetValueOrDefault(contest);
        return accounts.Where(account => account > 0).ToDictionary(account => account, account =>
            RecordedPrior(contest, account, display.GameUuid) + (adjustments?.GetValueOrDefault(account) ?? 0m));
    }

    public static void SetManualPrior(V27Settings settings, string contest, long accountId, decimal prior, decimal recorded)
    {
        if (!settings.SixiangPointAdjustments.TryGetValue(contest, out var accounts) || accounts is null)
            settings.SixiangPointAdjustments[contest] = accounts = [];
        accounts[accountId] = Math.Round(prior, 1) - recorded;
    }
}
