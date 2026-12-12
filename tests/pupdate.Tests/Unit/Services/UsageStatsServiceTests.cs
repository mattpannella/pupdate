using FluentAssertions;
using Pannella.Services;

namespace Pannella.Tests.Unit.Services;

[Collection("CommunityApi")]
public class UsageStatsServiceTests : IDisposable
{
    private const string JSON = """
        { "data": {
          "agg23.SNES": { "platform_id": "snes", "players": 2, "share": 0.667 },
          "other.SNES": { "platform_id": "snes", "players": 1, "share": 0.333 },
          "agg23.GB": { "platform_id": "gb", "players": 5, "share": 1 } } }
        """;

    public void Dispose() => UsageStatsService.Reset();

    [Fact]
    public void Parse_ReadsPlayersAndShare()
    {
        var data = UsageStatsService.Parse(JSON);

        data["agg23.SNES"].players.Should().Be(2);
        data["agg23.SNES"].share.Should().Be(0.667);
        data["agg23.SNES"].platform_id.Should().Be("snes");
    }

    [Fact]
    public void Players_ZeroWhenUnknownOrNotLoaded()
    {
        UsageStatsService.Players("agg23.SNES").Should().Be(0);

        UsageStatsService.Reset(UsageStatsService.Parse(JSON));

        UsageStatsService.Players("agg23.SNES").Should().Be(2);
        UsageStatsService.Players("nobody.Nothing").Should().Be(0);
        UsageStatsService.Get(null).Should().BeNull();
    }

    [Fact]
    public void ForPlatform_MostPlayedFirst()
    {
        UsageStatsService.Reset(UsageStatsService.Parse(JSON));

        UsageStatsService.ForPlatform("snes").Select(e => e.CoreId).Should().Equal("agg23.SNES", "other.SNES");
        UsageStatsService.ForPlatform("nes").Should().BeEmpty();
        UsageStatsService.ForPlatform(null).Should().BeEmpty();
    }
}
