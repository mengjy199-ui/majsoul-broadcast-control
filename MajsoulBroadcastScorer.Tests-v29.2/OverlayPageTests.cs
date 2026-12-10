using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.Tests.V27;

public sealed class OverlayPageTests
{
    [Fact]
    public void SixiangUsesIsolatedCardsAndNeverReadsRiichiState()
    {
        var html = ObsOverlayPage.Html;
        Assert.Contains("#stage.sixiang #bottom-left, #stage.sixiang #players", html);
        Assert.Contains("width: 292px; height: 1080px; padding-top: 178px", html);
        Assert.Contains("height: 902px; padding: 10px 12px 18px", html);
        Assert.Contains("100% 24px", html);
        var render = html.Split("function renderSixiang(")[1].Split("async function refresh(")[0];
        Assert.DoesNotContain("riichi", render, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("player.seat === seat", render);
        Assert.Contains("player.wind === '东' ? '東'", render);
        Assert.Contains("player.sixiangPortrait", render);
        Assert.Contains("/asset/sixiang-portrait-${seat}", render);
        Assert.DoesNotContain("player.hasAvatar", render);
        Assert.DoesNotContain("/asset/avatar-", render);
        Assert.DoesNotContain("image.style.objectPosition", render);
        Assert.Contains("transform-origin: 0 0", html);
        Assert.Contains("image.naturalWidth / image.naturalHeight >= 266 / 166", html);
        Assert.Contains("image.style.width = wide ? 'auto' : '100%'", html);
        Assert.Contains("image.style.height = wide ? '100%' : 'auto'", html);
        Assert.Contains("scale(${scale}) translate(${-50 + offsetX}%, ${-50 + offsetY}%)", render);
        Assert.Contains("minimumFractionDigits: 1, maximumFractionDigits: 1", html);
    }

    [Fact]
    public void Overlay_HasFixedCanvasAndFourSeamlessCards()
    {
        Assert.Contains("width: 1920px", ObsOverlayPage.Html);
        Assert.Contains("height: 1080px", ObsOverlayPage.Html);
        Assert.Contains("left: 370px", ObsOverlayPage.Html);
        Assert.Contains("top: 856px", ObsOverlayPage.Html);
        Assert.Contains("width: 1550px", ObsOverlayPage.Html);
        Assert.Contains("grid-template-columns: repeat(4, 1fr)", ObsOverlayPage.Html);
        Assert.Contains("for (let i = 0; i < 4; i++)", ObsOverlayPage.Html);
    }

    [Fact]
    public void Overlay_HasSelectableVerticalAvatarLayout()
    {
        Assert.Contains("state.layoutStyle === 'verticalAvatar'", ObsOverlayPage.Html);
        Assert.Contains("stage.classList.toggle('vertical-avatar'", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar #players", ObsOverlayPage.Html);
        Assert.Contains("grid-template-rows: repeat(4, 1fr)", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .avatar-shell", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .name", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .score", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .total", ObsOverlayPage.Html);
    }

    [Fact]
    public void VerticalAvatar_IsTransparentAndHidesAllLeftBackgroundLayers()
    {
        Assert.Contains("#stage.vertical-avatar #left-board,", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .player { width: 354px; height: auto; border: 0; background: transparent; }", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .info", ObsOverlayPage.Html);
        Assert.Contains("background: transparent", ObsOverlayPage.Html);
        Assert.DoesNotContain("border-bottom: 3px solid", ObsOverlayPage.Html);
    }

    [Fact]
    public void VerticalAvatar_ShowsWindBadgeAndRiichiBreathingRing()
    {
        Assert.Contains("#stage.vertical-avatar .wind", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .wind.east", ObsOverlayPage.Html);
        Assert.Contains("border-radius: 50%", ObsOverlayPage.Html);
        Assert.Contains(".player.riichi .avatar-shell", ObsOverlayPage.Html);
        Assert.Contains("@keyframes riichi-avatar-pulse", ObsOverlayPage.Html);
        Assert.Contains("prefers-reduced-motion: reduce", ObsOverlayPage.Html);
        Assert.Contains("root.append(info, avatarShell, name, team, wind)", ObsOverlayPage.Html);
    }

    [Fact]
    public void TeamMode_ReusesVerticalLayoutAndRendersAdaptiveTeamPills()
    {
        Assert.Contains("state.layoutStyle === 'teamMode'", ObsOverlayPage.Html);
        Assert.Contains("stage.classList.toggle('team-mode', teamMode)", ObsOverlayPage.Html);
        Assert.Contains("const team = document.createElement('div'); team.className = 'team'", ObsOverlayPage.Html);
        Assert.Contains("#stage.team-mode .team", ObsOverlayPage.Html);
        Assert.Contains("border-radius: 999px", ObsOverlayPage.Html);
        Assert.Contains("function fitTeam", ObsOverlayPage.Html);
        Assert.Contains("fitTeam(nodes.team, player.teamName)", ObsOverlayPage.Html);
        Assert.Contains("未设置队伍", ObsOverlayPage.Html);
    }

    [Fact]
    public void Overlay_UsesApiScoreAndManualCalculationPointsAsSeparateFields()
    {
        Assert.Contains("player.score", ObsOverlayPage.Html);
        Assert.Contains("player.totalPoints", ObsOverlayPage.Html);
        Assert.Contains("unit.textContent = 'pt'", ObsOverlayPage.Html);
        Assert.DoesNotContain("absolute.padStart(4, '0')", ObsOverlayPage.Html);
        Assert.Contains("String(Math.trunc(Number(value || 0)))", ObsOverlayPage.Html);
    }

    [Fact]
    public void VerticalAvatar_UsesBundledSourceHanSerifForNumbers()
    {
        Assert.Contains("font-family: \"Source Han Serif CN\"", ObsOverlayPage.Html);
        Assert.Contains("/asset/font-source-han-serif-cn-digits", ObsOverlayPage.Html);
        Assert.Contains("/asset/font-source-han-serif-cn-lower", ObsOverlayPage.Html);
        Assert.Contains("font-display: block", ObsOverlayPage.Html);
    }

    [Fact]
    public void NumericTransitions_RunOnlyAfterTheFirstChangedValue()
    {
        Assert.Contains("function transitionNumber", ObsOverlayPage.Html);
        Assert.Contains("previousValue !== null && numeric === previousValue", ObsOverlayPage.Html);
        Assert.Contains("previousValue === null ? null", ObsOverlayPage.Html);
        Assert.Contains("translateY(18px)", ObsOverlayPage.Html);
        Assert.Contains("translateY(-18px)", ObsOverlayPage.Html);
        Assert.Contains("numeric > previousValue", ObsOverlayPage.Html);
        Assert.Contains("prefers-reduced-motion: reduce", ObsOverlayPage.Html);
    }

    [Fact]
    public void Overlay_PreservesLastFrameWhenPollingFails()
    {
        Assert.Contains("保留最后一次成功画面", ObsOverlayPage.Html);
        Assert.DoesNotContain("playersRoot.innerHTML", ObsOverlayPage.Html);
    }

    [Fact]
    public void Overlay_AppliesLeftBoardCropFocus()
    {
        Assert.Contains("leftBoard.style.objectPosition", ObsOverlayPage.Html);
        Assert.Contains("state.leftBoardFocusX", ObsOverlayPage.Html);
        Assert.Contains("state.leftBoardFocusY", ObsOverlayPage.Html);
    }

    [Fact]
    public void Overlay_FitsLongNamesWithoutEllipsis()
    {
        Assert.Contains("function fitName", ObsOverlayPage.Html);
        Assert.Contains("size > 10", ObsOverlayPage.Html);
        Assert.Contains("fitName(nodes.name, player.nickname)", ObsOverlayPage.Html);
        var legacyCss = ObsOverlayPage.Html.Split("    .rev-shell {")[0];
        Assert.DoesNotContain("text-overflow: ellipsis", legacyCss);
    }

    [Fact]
    public void Overlay_FitsScoresInsideTheInformationColumn()
    {
        Assert.Contains(".score { position: absolute; left: 12px; right: 7px; top: 105px; height: 48px", ObsOverlayPage.Html);
        Assert.Contains("function fitScore", ObsOverlayPage.Html);
        Assert.Contains("size > 18", ObsOverlayPage.Html);
        Assert.Contains("fitScore(nodes.score, nodes.scoreValue, player.score)", ObsOverlayPage.Html);
    }

    [Fact]
    public void Overlay_AllowsAssetDraggingOnlyInEmbeddedPreview()
    {
        Assert.Contains("const previewMode", ObsOverlayPage.Html);
        Assert.Contains("asset-moved", ObsOverlayPage.Html);
        Assert.Contains("window.chrome?.webview?.postMessage", ObsOverlayPage.Html);
        Assert.Contains("body.preview #logo", ObsOverlayPage.Html);
        Assert.Contains("function placeFromState", ObsOverlayPage.Html);
        Assert.Contains("dragState === 'active'", ObsOverlayPage.Html);
        Assert.Contains("dragState === 'pending'", ObsOverlayPage.Html);
        Assert.Contains("Date.now() + 2000", ObsOverlayPage.Html);
        Assert.Contains("placeFromState(logo", ObsOverlayPage.Html);
        Assert.Contains("placeFromState(bottomLeft", ObsOverlayPage.Html);
    }

    [Fact]
    public void ReversalCardMatchesTheReferenceCanvasAndHidesOtherLayers()
    {
        var html = ObsOverlayPage.Html;
        var css = html[html.IndexOf("    .rev-shell {", StringComparison.Ordinal)..html.IndexOf("    .number-current", StringComparison.Ordinal)];
        Assert.Contains("left: 12px;", css);
        Assert.Contains("top: 188px;", css);
        Assert.Contains("width: 268px;", css);
        Assert.Contains("height: 874px;", css);
        Assert.Contains("height: 312px;", css);
        Assert.Contains("calc(100% - 24px)", css);
        Assert.Contains("clip-path: polygon", css);
        Assert.Contains("mask-image: linear-gradient", css);
        Assert.Contains(".rev-shell .opp-scrim", css);
        Assert.Contains("#stage.sixiang-reversal #left-board", html);
        Assert.Contains("#stage.sixiang-reversal #titles", html);
        Assert.Contains("#stage.sixiang-reversal #players", html);
        Assert.DoesNotContain("preview-toolbar", html);
        Assert.DoesNotContain("preview-backdrop", html);
    }

    [Fact]
    public void ReversalCardBindsOnlyTheSelectedPlayerAndConditionFields()
    {
        var html = ObsOverlayPage.Html;
        var renderStart = html.IndexOf("function renderSixiangReversal", StringComparison.Ordinal);
        var renderEnd = html.IndexOf("function place", renderStart, StringComparison.Ordinal);
        var render = html[renderStart..renderEnd];
        Assert.Contains("state.selectedReversal", render);
        Assert.Contains("reversal.targetLabel", render);
        Assert.Contains("reversal.tsumo", render);
        Assert.Contains("reversal.opponentThresholds", render);
        Assert.Contains("threshold.ronToTarget", render);
        Assert.Contains("threshold.dropWarning", render);
        Assert.Contains("applyReversalPortrait(row.image, opponent", render);
        Assert.Contains("text === '-' || text === '—'", html);
        Assert.DoesNotContain("reversal.rank", render);
        Assert.DoesNotContain("projectedTotalPoints", render);
        Assert.DoesNotContain("player.score", render);
        Assert.DoesNotContain("gap-point-total", render);
        Assert.DoesNotContain("gap-rank", render);
        Assert.Contains("<section id=\"gap-panel\"></section>", html);
        Assert.Contains("<section id=\"sixiang-reversal\">", html);
    }

    [Fact]
    public void ReversalImagesReadOnlyTheSharedPortraitAndKeepTheirOwnCrop()
    {
        var html = ObsOverlayPage.Html;
        var imageStart = html.IndexOf("function applyReversalPortrait", StringComparison.Ordinal);
        var imageEnd = html.IndexOf("function setReversalCondition", imageStart, StringComparison.Ordinal);
        var imageBinding = html[imageStart..imageEnd];
        Assert.Contains("player?.sixiangPortrait", imageBinding);
        Assert.Contains("portrait?.hasImage === true", imageBinding);
        Assert.Contains("/asset/sixiang-portrait-", imageBinding);
        Assert.Contains("portrait?.version", imageBinding);
        Assert.DoesNotContain("hasAvatar", imageBinding);
        Assert.DoesNotContain("/asset/avatar-", imageBinding);
        Assert.DoesNotContain("transform", imageBinding);
        Assert.DoesNotContain("posX", imageBinding);
        Assert.DoesNotContain("posY", imageBinding);
    }

    [Fact]
    public void PointSummary_UsesSmallStartAndGameWithLargestTotal()
    {
        Assert.Contains("startLabel.textContent = 'START'", ObsOverlayPage.Html);
        Assert.Contains("gameLabel.textContent = 'GAME'", ObsOverlayPage.Html);
        Assert.DoesNotContain("textContent = 'TOTAL'", ObsOverlayPage.Html);
        Assert.Contains("nodes.startValue.textContent", ObsOverlayPage.Html);
        Assert.Contains("nodes.gameValue.textContent", ObsOverlayPage.Html);

        Assert.Contains("nodes.startValue.textContent = signed(player.startPoints)", ObsOverlayPage.Html);
        Assert.Contains("nodes.gameValue.textContent = signed(player.gamePoints)", ObsOverlayPage.Html);

        Assert.Contains("#stage.vertical-avatar .score { left: 0; right: 0; top: 29px; height: 53px; color: white; text-align: left", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .point-split { position: absolute; left: 0; right: 0; top: 159px", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .point-cell { min-width: 0; display: grid; grid-template-columns: 55px minmax(0,1fr)", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .info { left: 176px; top: 0; width: 162px", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .name { left: 4px; top: 190px; width: 158px", ObsOverlayPage.Html);
        Assert.DoesNotContain("totalCaption", ObsOverlayPage.Html);
        Assert.Contains("#stage.vertical-avatar .total { left: 0; right: 0; top: 88px; height: 65px", ObsOverlayPage.Html);
        Assert.Contains("font-size: 44px", ObsOverlayPage.Html);
        Assert.Contains("stage.classList.contains('brand-avatar') ? 43 : verticalAvatar ? 46 : 29", ObsOverlayPage.Html);

    }

    [Fact]
    public void Refresh_IsSequential_AndSkipsUnchangedState()
    {
        Assert.Contains("previewMode ? '/api/preview-state' : '/api/state'", ObsOverlayPage.Html);
        Assert.Contains("let lastRevision = -1", ObsOverlayPage.Html);
        Assert.Contains("if (revision === lastRevision) return", ObsOverlayPage.Html);
        Assert.Contains("setTimeout(refresh, 250)", ObsOverlayPage.Html);
        Assert.DoesNotContain("setInterval(refresh, 250)", ObsOverlayPage.Html);
        Assert.Contains("controller.abort()", ObsOverlayPage.Html);
    }
}
