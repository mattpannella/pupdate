using FluentAssertions;
using Newtonsoft.Json;
using Pannella.Models.Settings;
using Pannella.Services;

namespace Pannella.Tests.Unit.Services;

[Collection("CommunityApi")]
public class UsageReportServiceTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void ShouldSubmit_RequiresPromptAnsweredAndOptedIn(bool promptCompleted, bool submit, bool expected)
    {
        var config = new Config { usage_prompt_completed = promptCompleted, submit_usage_data = submit };

        UsageReportService.ShouldSubmit(config).Should().Be(expected);
    }

    [Fact]
    public void BuildUrl_FormatsPlayedAtAsEscapedUtc()
    {
        var modified = new DateTime(2026, 12, 8, 20, 0, 0, DateTimeKind.Utc);

        UsageReportService.BuildUrl(modified).Should().Be(
            "https://openfpga-cores.mattpannella.workers.dev/usage?played_at=2026-12-08T20%3A00%3A00Z");
    }

    [Fact]
    public void GetRecentFilePath_PointsAtSystemRecentBin()
    {
        UsageReportService.GetRecentFilePath("/sd").Should().Be(Path.Combine("/sd", "System", "recent.bin"));
    }

    [Fact]
    public void SubmitInBackground_NoRecentFile_DoesNothing()
    {
        var config = new Config { usage_prompt_completed = true, submit_usage_data = true };
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        UsageReportService.SubmitInBackground(config, dir).Should().BeSameAs(Task.CompletedTask);
    }

    [Fact]
    public void SubmitInBackground_PromptNotAnswered_DoesNothing()
    {
        var config = new Config();

        UsageReportService.SubmitInBackground(config, Path.GetTempPath()).Should().BeSameAs(Task.CompletedTask);
    }

    [Fact]
    public void Defaults_OptedInButGatedUntilPromptAnswered()
    {
        var config = new Config();

        config.submit_usage_data.Should().BeTrue();
        config.usage_prompt_completed.Should().BeFalse();
        JsonConvert.SerializeObject(config).Should().NotContain("usage_prompt_completed");
    }
}
