using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private void UpdateObs(LiveDisplayState display)
    {
        var published = _stylePublication.PublishedStyle;
        var preview = _stylePublication.PreviewStyle;
        var count = display.Players.Count;
        var usesDeltas = (IsSixiang && count == 4) || ScoreDeltaPlayerCount(published) == count || ScoreDeltaPlayerCount(preview) == count;
        var projection = ObsOverlayProjection.Build(display, _settings, published, preview, _verticalCardPublication,
            _settingsStore.ResolveAsset, usesDeltas ? GetScoreDeltaLedger(count) : null,
            usesDeltas ? GetScoreDeltaPreviousPoints(display) : [],
            UsesSixiangPortrait && count == 4 ? GetSixiangPrior(display) : [],
            !UsesSixiangPortrait && count == 4 ? GetCachedReversalResults(display) : null);
        _obsServer.Update(projection.Published, projection.Preview, projection.Assets);
    }

    private IReadOnlyDictionary<int, ReversalPlayerResult> GetCachedReversalResults(LiveDisplayState display)
    {
        var key = string.Join('|', new[] { display.Honba.ToString(), display.RiichiSticks.ToString() }
            .Concat(display.Players.OrderBy(player => player.Seat)
                .Select(player => $"{player.Seat}:{player.Wind}:{player.Score}:{player.TotalPoints}")));
        if (string.Equals(key, _calculationKey, StringComparison.Ordinal))
            return _calculationCache;

        _calculationKey = key;
        try { _calculationCache = ObsOverlayProjection.CalculateReversalResults(display); }
        catch (ArgumentException) { _calculationCache = new Dictionary<int, ReversalPlayerResult>(); }
        return _calculationCache;
    }

    private static long VersionOf(string? path) => ObsOverlayServer.AssetVersion(path);
}
