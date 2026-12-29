using MajsoulBroadcastScorer.Core.V27;

namespace MajsoulBroadcastScorer.Tests.V27;

public sealed class OverlayStylePublicationTests
{
    [Fact]
    public void SelectingVerticalMatch_WaitsForConfirmationBeforePublishing()
    {
        var publication = new OverlayStylePublication(OverlayLayoutStyle.VerticalAvatar);

        var publishedImmediately = publication.Select(OverlayLayoutStyle.VerticalMatch);

        Assert.False(publishedImmediately);
        Assert.True(publication.HasPendingPublication);
        Assert.Equal(OverlayLayoutStyle.VerticalMatch, publication.PreviewStyle);
        Assert.Equal(OverlayLayoutStyle.VerticalAvatar, publication.PublishedStyle);

        Assert.True(publication.Confirm());
        Assert.False(publication.HasPendingPublication);
        Assert.Equal(OverlayLayoutStyle.VerticalMatch, publication.PublishedStyle);
    }

    [Fact]
    public void SelectingRegularStyle_PublishesImmediately()
    {
        var publication = new OverlayStylePublication(OverlayLayoutStyle.VerticalMatch);

        var publishedImmediately = publication.Select(OverlayLayoutStyle.HorizontalPlayers);

        Assert.True(publishedImmediately);
        Assert.False(publication.HasPendingPublication);
        Assert.Equal(OverlayLayoutStyle.HorizontalPlayers, publication.PublishedStyle);
    }

    [Fact]
    public void SelectingTeamMode_WaitsForConfirmationBeforePublishing()
    {
        var publication = new OverlayStylePublication(OverlayLayoutStyle.VerticalAvatar);

        var publishedImmediately = publication.Select(OverlayLayoutStyle.TeamMode);

        Assert.False(publishedImmediately);
        Assert.True(publication.HasPendingPublication);
        Assert.Equal(OverlayLayoutStyle.VerticalAvatar, publication.PublishedStyle);
        Assert.Equal(OverlayLayoutStyle.TeamMode, publication.PreviewStyle);
        Assert.True(publication.Confirm());
        Assert.Equal(OverlayLayoutStyle.TeamMode, publication.PublishedStyle);
    }

    [Fact]
    public void LeavingPendingVerticalMatch_CancelsThePendingPublication()
    {
        var publication = new OverlayStylePublication(OverlayLayoutStyle.VerticalAvatar);
        publication.Select(OverlayLayoutStyle.VerticalMatch);

        publication.Select(OverlayLayoutStyle.VerticalAvatar);

        Assert.False(publication.HasPendingPublication);
        Assert.Equal(OverlayLayoutStyle.VerticalAvatar, publication.PreviewStyle);
        Assert.Equal(OverlayLayoutStyle.VerticalAvatar, publication.PublishedStyle);
    }
}
