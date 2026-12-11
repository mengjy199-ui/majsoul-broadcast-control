using MajsoulBroadcastScorer.Core.V27;

namespace MajsoulBroadcastScorer.V27.Services;

internal static class RehearsalOverlay
{
    public static ObsProjection Build(RehearsalSession session, Func<string?, string?> resolveAsset)
    {
        var display = session.Display;
        var settings = session.Settings;
        var style = settings.OverlayStyle;
        return ObsOverlayProjection.Build(display, settings, style, style, new VerticalCardPublication(settings),
            resolveAsset, session.DeltaLedger, session.DeltaPrior, session.SixiangPrior,
            SixiangPointBook.Supports(style) ? null : ObsOverlayProjection.CalculateReversalResults(display));
    }
}
