using System.IO;
using MajsoulBroadcastScorer.Core.V27;

namespace MajsoulBroadcastScorer.V27.Services;

internal sealed record ObsProjection(
    ObsOverlayState Published, ObsOverlayState Preview, IReadOnlyDictionary<string, string?> Assets);

internal static class ObsOverlayProjection
{
    public static ObsProjection Build(
        LiveDisplayState display, V27Settings settings, OverlayLayoutStyle publishedStyle, OverlayLayoutStyle previewStyle,
        VerticalCardPublication verticalCards, Func<string?, string?> resolveAsset,
        ScoreDeltaLedger? ledger, IReadOnlyDictionary<long, decimal> previousPoints,
        IReadOnlyDictionary<long, decimal> sixiangPrior, IReadOnlyDictionary<int, ReversalPlayerResult>? calculatedBySeat)
    {
        var paths = new Dictionary<string, string?>
        {
            ["art-avatar-frame"] = Path.Combine(AppContext.BaseDirectory, "Assets", "Overlay", "mint-avatar-frame.png"),
            ["art-frieren-avatar-frame"] = Path.Combine(AppContext.BaseDirectory, "Assets", "Overlay", "frieren-avatar-frame.png"),
            ["art-name-divider"] = Path.Combine(AppContext.BaseDirectory, "Assets", "Overlay", "mint-name-divider.png"),
            ["left-board"] = resolveAsset(settings.LeftBoardPath),
            ["logo"] = resolveAsset(settings.LogoPath),
            ["bottom-left"] = resolveAsset(settings.BottomLeftPath),
            ["font-source-han-serif-cn-digits"] = Path.Combine(
                AppContext.BaseDirectory, "Assets", "Fonts", "SourceHanSerifCN-Digits.woff2"),
            ["font-source-han-serif-cn-lower"] = Path.Combine(
                AppContext.BaseDirectory, "Assets", "Fonts", "SourceHanSerifCN-LatinLower.woff2")
        };
        var playerCount = display.Players.Count;
        var usesSixiangPortrait = SixiangPointBook.Supports(publishedStyle);
        var sixiangScores = publishedStyle == OverlayLayoutStyle.SixiangCards && playerCount == 4
            ? ReversalConditionCalculator.CalculatePoints(display.Players.OrderBy(player => player.Seat)
                .Select(player => display.Ended ? player.ApiScore ?? player.Score : player.Score).ToArray(),
                display.Ended ? 0 : display.RiichiSticks)
            : null;

        var players = new List<ObsPlayerState>();
        foreach (var player in display.Players)
        {
            var deltaScore = display.Ended ? player.ApiScore ?? player.Score : player.Score;
            var cumulative = previousPoints.TryGetValue(player.AccountId, out var previous)
                ? ledger?.ProjectedTotal(previous, deltaScore) : null;
            var path = usesSixiangPortrait ? null : resolveAsset(player.AvatarPath);
            var framePath = usesSixiangPortrait ? null
                : player.AvatarFrameMode == AvatarFrameDisplayMode.Default ? ResolveEventFrame(settings.EventFrame, resolveAsset) : resolveAsset(player.AvatarFramePath);
            paths[$"avatar-{player.Seat}"] = path;
            paths[$"avatar-frame-{player.Seat}"] = framePath;
            var points = calculatedBySeat?.GetValueOrDefault(player.Seat);
            players.Add(new ObsPlayerState(
                player.Seat,
                WindText.FromCode(player.Wind),
                player.Nickname,
                player.TeamName,
                player.Score,
                player.TotalPoints,
                points?.CurrentPoints ?? 0,
                points?.ProjectedTotalPoints ?? player.TotalPoints,
                player.Riichi,
                false,
                path is not null,
                VersionOf(path),
                player.AvatarFrameMode switch
                {
                    AvatarFrameDisplayMode.Custom => "custom",
                    AvatarFrameDisplayMode.Hidden => "hidden",
                    AvatarFrameDisplayMode.Default when settings.EventFrame == "mint" => "mint",
                    _ => "custom"
                },
                framePath is not null,
                VersionOf(framePath))
            {
                SanmaCumulative = playerCount == 3 ? cumulative : null,
                SanmaThisGame = playerCount == 3 ? ledger?.CurrentGamePoints(deltaScore) : null,
                FrierenFourCumulative = playerCount == 4 ? cumulative : null,
                SixiangPortrait = usesSixiangPortrait ? CollectPortrait(settings.Players[player.Seat], paths, resolveAsset) : null,
                SixiangGamePoints = sixiangScores?[player.Seat],
                SixiangTotalPoints = sixiangScores is not null && sixiangPrior.TryGetValue(player.AccountId, out var prior)
                    ? prior + sixiangScores[player.Seat] : null
            });
        }

        IReadOnlyList<ObsReversalPlayerState> reversals = [];
        ObsSelectedReversalState? ProjectReversal(OverlayLayoutStyle style) => style switch
        {
            OverlayLayoutStyle.GapConditions => ObsReversalProjection.Create(display, settings.GapSelectedSeat, settings.GapTargetMode),
            OverlayLayoutStyle.SixiangReversal => ObsReversalProjection.Create(display, settings.GapSelectedSeat, settings.GapTargetMode, sixiangPrior),
            _ => null
        };

        var publishedReversal = ProjectReversal(publishedStyle);

        ObsOverlayState CreateState(OverlayLayoutStyle style, bool preview) => new(
            style switch
            {
                OverlayLayoutStyle.VerticalAvatar => "verticalAvatar",
                OverlayLayoutStyle.FrierenVerticalAvatar => "frierenVerticalAvatar",
                OverlayLayoutStyle.FrierenSanma => "frierenSanma",
                OverlayLayoutStyle.VerticalMatch => "verticalMatch",
                OverlayLayoutStyle.TeamMode => "teamMode",
                OverlayLayoutStyle.GapConditions => "gapConditions",
                OverlayLayoutStyle.SixiangCards => "sixiangCards",
                OverlayLayoutStyle.SixiangReversal => "sixiangReversal",
                _ => "horizontalPlayers"
            },
            settings.Department,
            settings.MatchText,
            display.RoundLabel,
            display.Honba,
            display.RiichiSticks,
            display.ShowTotalPoints,
            paths["left-board"] is not null,
            VersionOf(paths["left-board"]),
            settings.LeftBoardFocusX,
            settings.LeftBoardFocusY,
            Layout(settings.LogoLayout, paths["logo"]),
            Layout(settings.BottomLeftLayout, paths["bottom-left"]),
            settings.GapSelectedSeat,
            style == OverlayLayoutStyle.SixiangCards
                ? playerCount == 4 ? players : []
                : DeltaPlayerCount(style) is 0 || DeltaPlayerCount(style) == playerCount ? players : [],
            reversals,
            style == publishedStyle ? publishedReversal : ProjectReversal(style))
        {
            SixiangPrimary = settings.SixiangPrimary.ToString(),
            SixiangSecondary = settings.SixiangSecondary.ToString(),
            VerticalNameMode = (preview ? verticalCards.Preview : verticalCards.Published).NameKey,
            VerticalNumberMode = (preview ? verticalCards.Preview : verticalCards.Published).NumberKey,
            SanmaNumberMode = settings.SanmaNumber switch
            {
                SanmaNumberContent.ThisGame => "thisGame",
                SanmaNumberContent.Cumulative => "cumulative",
                _ => "score"
            },
            FrierenFourNumberMode = settings.FrierenFourShowCumulative ? "cumulative" : "score",
            CardNames = settings.CardNames, TeamFont = settings.TeamFont, AvatarScale = settings.AvatarScale,
            AvatarOffsetX = settings.AvatarOffsetX, AvatarOffsetY = settings.AvatarOffsetY,
            SanmaPlayerGap = settings.SanmaPlayerGap
        };

        return new(CreateState(publishedStyle, false), CreateState(previewStyle, true), paths);
    }

    public static int DeltaPlayerCount(OverlayLayoutStyle style) => style switch
    {
        OverlayLayoutStyle.FrierenSanma => 3,
        OverlayLayoutStyle.FrierenVerticalAvatar => 4,
        _ => 0
    };

    public static string? ResolveEventFrame(string frame, Func<string?, string?> resolveAsset) => frame switch
    {
        "mint" or "frieren" => Path.Combine(AppContext.BaseDirectory, "Assets", "Overlay",
            frame == "mint" ? "mint-avatar-frame.png" : "frieren-avatar-frame.png"),
        _ => resolveAsset(frame)
    };

    private static ObsSixiangPortraitState CollectPortrait(PlayerSlotSettings player,
        IDictionary<string, string?> paths, Func<string?, string?> resolveAsset)
    {
        var portrait = player.SixiangPortrait;
        var path = resolveAsset(portrait.Path);
        paths[ObsOverlayServer.SixiangPortraitAssetKey(player.Seat)] = path;
        return new(path is not null, VersionOf(path), portrait.Scale, portrait.PosX, portrait.PosY);
    }

    internal static IReadOnlyDictionary<int, ReversalPlayerResult> CalculateReversalResults(LiveDisplayState display)
    {
        var inputs = display.Players.OrderBy(player => player.Seat)
            .Select(player => new ReversalPlayerInput(
                player.Seat,
                player.Wind,
                player.Score,
                player.TotalPoints))
            .ToArray();
        return ReversalConditionCalculator.Calculate(inputs, display.Honba, display.RiichiSticks)
            .ToDictionary(item => item.Seat);
    }

    private static ObsAssetLayout Layout(AssetLayout layout, string? path) =>
        new(path is not null, VersionOf(path), layout.X, layout.Y, layout.Width, layout.Height);

    private static long VersionOf(string? path) => ObsOverlayServer.AssetVersion(path);
}
