using FluentAssertions;
using Pannella.Models.Ratings;
using Pannella.Services;

namespace Pannella.Tests.Unit.Services;

[Collection("CommunityApi")]
public class CommunityApiDownTests : IDisposable
{
    private readonly string original = ApiEndpoints.BASE;

    public CommunityApiDownTests()
    {
        ApiEndpoints.BASE = "http://127.0.0.1:9";   // nothing listens on the discard port
        RatingsService.Reset();
        UsageStatsService.Reset();
    }

    public void Dispose()
    {
        ApiEndpoints.BASE = original;
        RatingsService.Reset();
        UsageStatsService.Reset();
    }

    [Fact]
    public void Ratings_ApiDown_LoadsEmptyWithoutThrowing()
    {
        RatingsService.EnsureLoaded().Should().BeFalse();

        RatingsService.Questions.Should().BeEmpty();
        RatingsService.RatingQuestion.Should().BeNull();
        RatingsService.TryGetRating("agg23.SNES", out _, out _).Should().BeFalse();
        RatingsService.GetMine("agg23.SNES", "rating").Should().BeNull();
    }

    [Fact]
    public void Rate_ApiDown_ReportsUnavailable()
    {
        var result = RatingsService.Rate("agg23.SNES", "rating", "4");

        result.Outcome.Should().Be(RateOutcome.Unavailable);
        RatingsService.GetMine("agg23.SNES", "rating").Should().BeNull();
    }

    [Fact]
    public async Task UsageStats_ApiDown_LoadsEmptyWithoutThrowing()
    {
        await UsageStatsService.LoadInBackground();

        UsageStatsService.Loaded.Should().BeFalse();
        UsageStatsService.Players("agg23.SNES").Should().Be(0);
        UsageStatsService.ForPlatform("snes").Should().BeEmpty();
    }

    [Fact]
    public void UpdatedHandler_Throwing_DoesNotEscape()
    {
        Action boom = () => throw new InvalidOperationException("ui gone");
        RatingsService.Updated += boom;

        try
        {
            var act = () => RatingsService.EnsureLoaded();
            act.Should().NotThrow();
        }
        finally
        {
            RatingsService.Updated -= boom;
        }
    }
}
