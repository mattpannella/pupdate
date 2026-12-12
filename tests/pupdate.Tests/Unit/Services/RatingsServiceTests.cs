using System.Net;
using FluentAssertions;
using Pannella.Helpers;
using Pannella.Models.OpenFPGA_Cores_Inventory.V3;
using Pannella.Models.Ratings;
using Pannella.Services;

namespace Pannella.Tests.Unit.Services;

[Collection("CommunityApi")]
public class RatingsServiceTests : IDisposable
{
    private const string QUESTIONS_JSON = """
        { "data": [ { "key": "rating", "label": "Your rating", "prompt": "How would you rate this core?", "weight": 1,
          "choices": [ { "key": "1", "label": "1 star", "score": 1 }, { "key": "2", "label": "2 stars", "score": 2 },
                       { "key": "3", "label": "3 stars", "score": 3 }, { "key": "4", "label": "4 stars", "score": 4 },
                       { "key": "5", "label": "5 stars", "score": 5 } ] } ] }
        """;

    private const string SCORES_JSON = """
        { "data": { "agg23.NES": { "n": 3, "score": 4.7,
          "questions": { "rating": { "1": 0, "2": 0, "3": 0, "4": 1, "5": 2, "total": 3 } } } } }
        """;

    public void Dispose() => RatingsService.Reset();

    private static void Seed(Dictionary<string, string> mine = null) =>
        RatingsService.Reset(RatingsService.ParseQuestions(QUESTIONS_JSON), RatingsService.ParseScores(SCORES_JSON),
            mine ?? new Dictionary<string, string>());

    [Fact]
    public void ParseQuestions_ReadsPromptAndChoicesInOrder()
    {
        var questions = RatingsService.ParseQuestions(QUESTIONS_JSON);

        questions.Should().ContainSingle();
        questions[0].key.Should().Be("rating");
        questions[0].prompt.Should().Be("How would you rate this core?");
        questions[0].choices.Select(c => c.key).Should().Equal("1", "2", "3", "4", "5");
    }

    [Fact]
    public void ParseScores_KeepsTotalOutOfTheTally()
    {
        Seed();

        RatingsService.GetTally("agg23.NES", "rating").Should().NotContainKey("total");
        RatingsService.GetTally("agg23.NES", "rating")["5"].Should().Be(2);
    }

    [Fact]
    public void ParseMine_ReadsCoreAndQuestionKeys()
    {
        RatingsService.ParseMine("""{ "data": { "agg23.SNES|rating": "5" } }""")
            .Should().Contain("agg23.SNES|rating", "5");
    }

    [Fact]
    public void TryGetRating_AveragesTheRatingQuestion()
    {
        Seed();

        RatingsService.TryGetRating("agg23.NES", out double average, out int count).Should().BeTrue();
        average.Should().Be(4.7);
        count.Should().Be(3);
        RatingsText.Compact("agg23.NES").Should().Be("4.7 (3)");
    }

    [Fact]
    public void TryGetRating_NoRatingQuestion_ReturnsFalse()
    {
        RatingsService.Reset(new List<RatingQuestion>(), RatingsService.ParseScores(SCORES_JSON));

        RatingsService.TryGetRating("agg23.NES", out _, out _).Should().BeFalse();
        RatingsText.Compact("agg23.NES").Should().BeEmpty();
        RatingsService.RatingQuestion.Should().BeNull();
    }

    [Fact]
    public void TryGetRating_NotLoaded_ReturnsFalse()
    {
        RatingsService.Reset();

        RatingsService.TryGetRating("agg23.NES", out _, out _).Should().BeFalse();
        RatingsService.Loaded.Should().BeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{\"ok\":true}", RateOutcome.Ok)]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":\"unknown core\"}", RateOutcome.UnknownCore)]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":\"unknown choice\"}", RateOutcome.Failed)]
    [InlineData(HttpStatusCode.TooManyRequests, "{\"error\":\"Too many votes\"}", RateOutcome.RateLimited)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", RateOutcome.Unavailable)]
    [InlineData(HttpStatusCode.Forbidden, "not json", RateOutcome.Failed)]
    public void MapResponse_MapsStatusToOutcome(HttpStatusCode status, string body, RateOutcome expected)
    {
        RatingsService.MapResponse(status, body, false).Outcome.Should().Be(expected);
    }

    [Fact]
    public void MapResponse_Withdraw_SaysWithdrawn()
    {
        RatingsService.MapResponse(HttpStatusCode.OK, "{}", true).Message.Should().Be("Rating withdrawn.");
    }

    [Fact]
    public void ApplyLocally_NewRating_AddsToTallyAndVoters()
    {
        Seed();

        RatingsService.ApplyLocally("agg23.NES", "rating", "1");

        RatingsService.GetMine("agg23.NES", "rating").Should().Be("1");
        RatingsService.TryGetRating("agg23.NES", out double average, out int count);
        count.Should().Be(4);
        average.Should().Be(3.8);
    }

    [Fact]
    public void ApplyLocally_ChangeThenWithdraw_MovesAndRemovesTheVote()
    {
        Seed(new Dictionary<string, string> { ["agg23.NES|rating"] = "4" });

        RatingsService.ApplyLocally("agg23.NES", "rating", "5");
        RatingsService.GetTally("agg23.NES", "rating")["4"].Should().Be(0);
        RatingsService.GetTally("agg23.NES", "rating")["5"].Should().Be(3);

        RatingsService.ApplyLocally("agg23.NES", "rating", "");
        RatingsService.GetMine("agg23.NES", "rating").Should().BeNull();
        RatingsService.GetTally("agg23.NES", "rating")["5"].Should().Be(2);
    }

    [Fact]
    public void ApplyLocally_UnratedCore_CreatesItsTally()
    {
        Seed();

        RatingsService.ApplyLocally("agg23.SNES", "rating", "5");

        RatingsText.Compact("agg23.SNES").Should().Be("5.0 (1)");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void CanRate_NeedsAnInventoryCore(bool inInventory, bool expected)
    {
        var core = new Core { id = "agg23.SNES", repository = inInventory ? new Repository() : null };

        RatingsService.CanRate(core).Should().Be(expected);
        RatingsService.CanRate(null).Should().BeFalse();
    }

    [Fact]
    public void RatingsText_BreakdownListsHighestFirstWithCounts()
    {
        Seed();

        var lines = RatingsText.Breakdown("agg23.NES", RatingsService.RatingQuestion);

        lines.Should().HaveCount(5);
        lines[0].Should().StartWith("*****").And.EndWith("2");
        lines[4].Should().StartWith("*----").And.EndWith("0");
        RatingsText.Summary("agg23.NES", RatingsService.RatingQuestion).Should().Be("***** 4.7 from 3 ratings");
        RatingsText.Mine("agg23.NES", RatingsService.RatingQuestion).Should().Be("not rated");
        RatingsText.Summary("agg23.SNES", RatingsService.RatingQuestion).Should().Be("No ratings yet");
    }

    [Fact]
    public void RatingsText_StarsOnlyForTheRatingQuestion()
    {
        var other = new RatingQuestion { key = "recommend", choices = { new RatingChoice { key = "1", label = "Yes" } } };

        RatingsText.ChoiceLabel(other, other.choices[0]).Should().Be("Yes");
        RatingsText.ChoiceLabel(new RatingQuestion { key = "rating" }, new RatingChoice { key = "3", label = "3 stars" })
            .Should().Be("***--");
        RatingsText.ChoiceLabel(new RatingQuestion { key = "rating" }, new RatingChoice { key = "9", label = "odd" })
            .Should().Be("odd");
    }
}
