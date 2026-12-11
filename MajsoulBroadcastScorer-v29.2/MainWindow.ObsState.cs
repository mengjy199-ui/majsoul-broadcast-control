using System.IO;
using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.V27;

public partial class MainWindow
{
    private void UpdateObs(LiveDisplayState display)
    {
        var paths = new Dictionary<string, string?>
        {
            ["art-avatar-frame"] = Path.Combine(AppContext.BaseDirectory, "Assets", "Overlay", "mint-avatar-frame.png"),
            ["art-frieren-avatar-frame"] = Path.Combine(AppContext.BaseDirectory, "Assets", "Overlay", "frieren-avatar-frame.png"),
            ["art-name-divider"] = Path.Combine(AppContext.BaseDirectory, "Assets", "Overlay", "mint-name-divider.png"),
            ["left-board"] = _settingsStore.ResolveAsset(_settings.LeftBoardPath),
            ["logo"] = _settingsStore.ResolveAsset(_settings.LogoPath),
            ["bottom-left"] = _settingsStore.ResolveAsset(_settings.BottomLeftPath),
            ["font-source-han-serif-cn-digits"] = Path.Combine(
                AppContext.BaseDirectory, "Assets", "Fonts", "SourceHanSerifCN-Digits.woff2"),
            ["font-source-han-serif-cn-lower"] = Path.Combine(
                AppContext.BaseDirectory, "Assets", "Fonts", "SourceHanSerifCN-LatinLower.woff2")
        };
        var calculatedBySeat = !UsesSixiangPortrait && display.Players.Count == 4 ? GetCachedReversalResults(display) : null;
        var playerCount = display.Players.Count;
        var useScoreDeltas = (IsSixiang && playerCount == 4) || ScoreDeltaPlayerCount(_stylePublication.PublishedStyle) == playerCount ||
            ScoreDeltaPlayerCount(_stylePublication.PreviewStyle) == playerCount;
        var ledger = useScoreDeltas ? GetScoreDeltaLedger(playerCount) : null;
        var previousPoints = useScoreDeltas ? GetScoreDeltaPreviousPoints(display) : [];

        var sixiangScores = IsSixiang && playerCount == 4
            ? ReversalConditionCalculator.CalculatePoints(display.Players.OrderBy(player => player.Seat)
                .Select(player => display.Ended ? player.ApiScore ?? player.Score : player.Score).ToArray(),
                display.Ended ? 0 : display.RiichiSticks)
            : null;
        var sixiangPrior = UsesSixiangPortrait && playerCount == 4 ? GetSixiangPrior(display) : [];

        var players = new List<ObsPlayerState>();
        foreach (var player in display.Players)
        {
            var deltaScore = display.Ended ? player.ApiScore ?? player.Score : player.Score;
            var cumulative = previousPoints.TryGetValue(player.AccountId, out var previous)
                ? ledger?.ProjectedTotal(previous, deltaScore) : null;
            var path = UsesSixiangPortrait ? null : _settingsStore.ResolveAsset(player.AvatarPath);
            var framePath = UsesSixiangPortrait ? null
                : player.AvatarFrameMode == AvatarFrameDisplayMode.Default ? ResolveEventFrame() : _settingsStore.ResolveAsset(player.AvatarFramePath);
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
                    AvatarFrameDisplayMode.Default when _settings.EventFrame == "mint" => "mint",
                    _ => "custom"
                },
                framePath is not null,
                VersionOf(framePath))
            {
                SanmaCumulative = playerCount == 3 ? cumulative : null,
                SanmaThisGame = playerCount == 3 ? ledger?.CurrentGamePoints(deltaScore) : null,
                FrierenFourCumulative = playerCount == 4 ? cumulative : null,
                SixiangPortrait = CollectSixiangPortrait(player.Seat, paths),
                SixiangGamePoints = sixiangScores?[player.Seat],
                SixiangTotalPoints = sixiangScores is not null && sixiangPrior.TryGetValue(player.AccountId, out var prior)
                    ? prior + sixiangScores[player.Seat] : null
            });
        }

        IReadOnlyList<ObsReversalPlayerState> reversals = [];
        ObsSelectedReversalState? ProjectReversal(OverlayLayoutStyle style) => style switch
        {
            OverlayLayoutStyle.GapConditions => ObsReversalProjection.Create(display, _settings.GapSelectedSeat, _settings.GapTargetMode),
            OverlayLayoutStyle.SixiangReversal => ObsReversalProjection.Create(display, _settings.GapSelectedSeat, _settings.GapTargetMode, sixiangPrior),
            _ => null
        };

        var publishedStyle = _stylePublication.PublishedStyle;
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
            _settings.Department,
            _settings.MatchText,
            display.RoundLabel,
            display.Honba,
            display.RiichiSticks,
            display.ShowTotalPoints,
            paths["left-board"] is not null,
            VersionOf(paths["left-board"]),
            _settings.LeftBoardFocusX,
            _settings.LeftBoardFocusY,
            Layout(_settings.LogoLayout, paths["logo"]),
            Layout(_settings.BottomLeftLayout, paths["bottom-left"]),
            _settings.GapSelectedSeat,
            style == OverlayLayoutStyle.SixiangCards
                ? playerCount == 4 ? players : []
                : ScoreDeltaPlayerCount(style) is 0 || ScoreDeltaPlayerCount(style) == playerCount ? players : [],
            reversals,
            style == publishedStyle ? publishedReversal : ProjectReversal(style))
        {
            SixiangPrimary = _settings.SixiangPrimary.ToString(),
            SixiangSecondary = _settings.SixiangSecondary.ToString(),
            VerticalNameMode = (preview ? _verticalCardPublication.Preview : _verticalCardPublication.Published).NameKey,
            VerticalNumberMode = (preview ? _verticalCardPublication.Preview : _verticalCardPublication.Published).NumberKey,
            SanmaNumberMode = _settings.SanmaNumber switch
            {
                SanmaNumberContent.ThisGame => "thisGame",
                SanmaNumberContent.Cumulative => "cumulative",
                _ => "score"
            },
            FrierenFourNumberMode = _settings.FrierenFourShowCumulative ? "cumulative" : "score",
            CardNames = _settings.CardNames, TeamFont = _settings.TeamFont, AvatarScale = _settings.AvatarScale,
            AvatarOffsetX = _settings.AvatarOffsetX, AvatarOffsetY = _settings.AvatarOffsetY,
            SanmaPlayerGap = _settings.SanmaPlayerGap
        };

        _obsServer.Update(
            CreateState(_stylePublication.PublishedStyle, false),
            CreateState(_stylePublication.PreviewStyle, true),
            paths);
    }

    private static IReadOnlyDictionary<int, ReversalPlayerResult> CalculateReversalResults(LiveDisplayState display)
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

    private IReadOnlyDictionary<int, ReversalPlayerResult> GetCachedReversalResults(LiveDisplayState display)
    {
        var key = string.Join('|', new[] { display.Honba.ToString(), display.RiichiSticks.ToString() }
            .Concat(display.Players.OrderBy(player => player.Seat)
                .Select(player => $"{player.Seat}:{player.Wind}:{player.Score}:{player.TotalPoints}")));
        if (string.Equals(key, _calculationKey, StringComparison.Ordinal))
            return _calculationCache;

        _calculationKey = key;
        try { _calculationCache = CalculateReversalResults(display); }
        catch (ArgumentException) { _calculationCache = new Dictionary<int, ReversalPlayerResult>(); }
        return _calculationCache;
    }

    private static ObsAssetLayout Layout(AssetLayout layout, string? path) =>
        new(path is not null, VersionOf(path), layout.X, layout.Y, layout.Width, layout.Height);

    private static long VersionOf(string? path) => ObsOverlayServer.AssetVersion(path);
}
