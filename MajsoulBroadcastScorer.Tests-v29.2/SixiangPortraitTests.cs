using MajsoulBroadcastScorer.Core.V27;
using MajsoulBroadcastScorer.V27.Services;

namespace MajsoulBroadcastScorer.Tests.V27;

public sealed class SixiangPortraitTests
{
    [Fact]
    public void NormalizeResetAndClearHaveIndependentEffects()
    {
        var portrait = new SixiangPortraitSettings { Path = " assets/portrait.png ", Scale = 9, PosX = -103, PosY = 103 };
        portrait.Normalize();
        Assert.Equal("assets/portrait.png", portrait.Path);
        Assert.Equal(6, portrait.Scale);
        Assert.Equal(-80, portrait.PosX);
        Assert.Equal(80, portrait.PosY);
        portrait.Scale = 0;
        portrait.Normalize();
        Assert.Equal(0.5, portrait.Scale);
        portrait.Scale = double.NaN;
        portrait.PosX = double.PositiveInfinity;
        portrait.PosY = double.NegativeInfinity;
        portrait.Normalize();
        Assert.Equal((1, 0, 0), (portrait.Scale, portrait.PosX, portrait.PosY));

        portrait.PosX = 70;
        var copy = portrait.Clone();
        copy.ResetTransform();
        Assert.Equal("assets/portrait.png", copy.Path);
        Assert.Equal((1, 0, 0), (copy.Scale, copy.PosX, copy.PosY));
        Assert.Equal(70, portrait.PosX);
        portrait.Clear();
        Assert.Empty(portrait.Path);
        Assert.Equal(70, portrait.PosX);
    }

    [Fact]
    public void LegacyFocusUsesImageAspectAndIsConvertedOnlyOnce()
    {
        var settings = V27SettingsJson.Deserialize("""
            {"players":[{"seat":0,"sixiangPortrait":{"path":"assets/tall.png","scale":2,"posX":100,"posY":0}}]}
            """);
        var portrait = settings.Players[0].SixiangPortrait;
        Assert.True(portrait.UsesLegacyFocus);
        Assert.Equal(100, portrait.PosX);

        portrait.ConvertLegacyFocus(0.5);
        Assert.Equal((-25, 42), (portrait.PosX, portrait.PosY));
        var restored = V27SettingsJson.Deserialize(V27SettingsJson.Serialize(settings)).Players[0].SixiangPortrait;
        Assert.False(restored.UsesLegacyFocus);
        restored.ConvertLegacyFocus(3);
        Assert.Equal(portrait, restored);
    }

    [Fact]
    public void PortraitFollowsAccountWithItsTransformAndReplacementStartsEmpty()
    {
        var settings = new V27Settings();
        settings.Players[0].AccountId = 101;
        settings.Players[0].AvatarPath = "assets/avatar-a.png";
        settings.Players[0].SixiangPortrait = new() { Path = "assets/portrait-a.png", Scale = 1.7, PosX = 40, PosY = 45 };
        settings.Players[1].AccountId = 102;
        settings.Players[1].SixiangPortrait = new() { Path = "assets/portrait-b.png", PosY = 70 };

        BroadcastPlayerState[] swap = [new() { Seat = 0, AccountId = 102 }, new() { Seat = 1, AccountId = 101 }];
        Assert.True(settings.BindPlayersToAccounts(swap));
        Assert.False(settings.BindPlayersToAccounts(swap));
        Assert.Equal("assets/portrait-b.png", settings.Players[0].SixiangPortrait.Path);
        var moved = settings.Players[1];
        Assert.Equal("assets/avatar-a.png", moved.AvatarPath);
        Assert.Equal("assets/portrait-a.png", moved.SixiangPortrait.Path);
        Assert.Equal((1.7, 40, 45), (moved.SixiangPortrait.Scale, moved.SixiangPortrait.PosX, moved.SixiangPortrait.PosY));

        swap[1] = new() { Seat = 1, AccountId = 103 };
        Assert.True(settings.BindPlayersToAccounts(swap));
        Assert.Equal(103, moved.AccountId);
        Assert.Equal(new SixiangPortraitSettings(), moved.SixiangPortrait);
        Assert.Equal(70, settings.Players[0].SixiangPortrait.PosY);
    }

    [Fact]
    public async Task SavedPortraitNeverChangesAvatarFrameOrModeAcrossStyles()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var store = new SettingsStore(directory.FullName);
            var settings = new V27Settings { OverlayStyle = OverlayLayoutStyle.FrierenVerticalAvatar };
            var player = settings.Players[0];
            player.AvatarPath = "assets/avatar.png";
            player.AvatarMode = AvatarDisplayMode.Transparent;
            player.AvatarFramePath = "assets/frame.png";
            player.AvatarFrameMode = AvatarFrameDisplayMode.Custom;
            await store.SaveAsync(settings);
            settings = await store.LoadAsync();
            Assert.Empty(settings.Players[0].SixiangPortrait.Path);
            settings.OverlayStyle = OverlayLayoutStyle.SixiangReversal;
            var portraitFile = Path.Combine(directory.FullName, "source.png");
            await File.WriteAllBytesAsync(portraitFile, [4, 5, 6]);
            var portraitPath = await store.ImportAssetAsync(portraitFile, "sixiang-portrait-0-123");
            settings.Players[0].SixiangPortrait = new() { Path = portraitPath, Scale = 6, PosX = -80, PosY = 79.5 };
            await store.SaveAsync(settings);
            settings = await store.LoadAsync();
            settings.OverlayStyle = OverlayLayoutStyle.SixiangCards;
            await store.SaveAsync(settings);
            settings = await store.LoadAsync();
            Assert.Equal(portraitPath, settings.Players[0].SixiangPortrait.Path);
            settings.OverlayStyle = OverlayLayoutStyle.FrierenVerticalAvatar;
            await store.SaveAsync(settings);
            player = (await store.LoadAsync()).Players[0];
            Assert.Equal("assets/avatar.png", player.AvatarPath);
            Assert.Equal(AvatarDisplayMode.Transparent, player.AvatarMode);
            Assert.Equal("assets/frame.png", player.AvatarFramePath);
            Assert.Equal(AvatarFrameDisplayMode.Custom, player.AvatarFrameMode);
            Assert.Equal("assets/sixiang-portrait-0-123.png", player.SixiangPortrait.Path);
            Assert.Equal((6, -80, 79.5), (player.SixiangPortrait.Scale, player.SixiangPortrait.PosX, player.SixiangPortrait.PosY));

            settings = await store.LoadAsync();
            settings.OverlayStyle = OverlayLayoutStyle.SixiangReversal;
            settings.Players[0].SixiangPortrait.Clear();
            await store.SaveAsync(settings);
            player = (await store.LoadAsync()).Players[0];
            Assert.Empty(player.SixiangPortrait.Path);
            Assert.Equal("assets/avatar.png", player.AvatarPath);
            Assert.Equal("assets/frame.png", player.AvatarFramePath);
        }
        finally { directory.Delete(true); }
    }
}
