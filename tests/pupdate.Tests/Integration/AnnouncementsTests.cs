using FluentAssertions;
using Pannella.Helpers;
using Pannella.Services;
using Pannella.Models.Settings;
using Pannella.Tests.Fixtures;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace Pannella.Tests.Integration;

[Collection(HttpStateCollection.Name)]
public class AnnouncementsTests : IDisposable
{
    private const string Catalog = """
        { "plugins": [ { "id": "builder", "repo": "owner/builder", "name": "Builder", "description": "Builds things." } ] }
        """;

    private readonly OrchestrationFixture _fx = new();
    private readonly WireMockFixture _mock;
    private readonly string _origReleases;

    public AnnouncementsTests(WireMockFixture mock)
    {
        _mock = mock;
        _mock.Reset();
        _origReleases = GithubApiService.RELEASES;
        GithubApiService.RELEASES = _mock.BaseUrl + "/repos/{0}/{1}/releases";
    }

    public void Dispose()
    {
        GithubApiService.RELEASES = _origReleases;
        CoresService.ResetCachesForTests();
        _fx.Dispose();
    }

    private void Start(string announcementsJson, string catalogJson = Catalog)
    {
        if (announcementsJson != null)
            File.WriteAllText(Path.Combine(_fx.WorkDir, "announcements.json"), announcementsJson);

        File.WriteAllText(Path.Combine(_fx.WorkDir, "plugins.json"), catalogJson);
        _fx.WriteInventory(Array.Empty<Pannella.Models.OpenFPGA_Cores_Inventory.V3.Core>(),
            Array.Empty<Pannella.Models.OpenFPGA_Cores_Inventory.V3.Platform>());
        _fx.WriteSettings();
        CoresService.ResetCachesForTests();
        ServiceHelper.Initialize(_fx.PocketDir, _fx.SettingsDir);
        ServiceHelper.SettingsService.Config.use_local_announcements = true;
    }

    private static string Announcement(string message) =>
        $$"""{ "announcement": { "title": "Notice", "message": "{{message}}" } }""";

    private static void Restart()
    {
        CoresService.ResetCachesForTests();
        ServiceHelper.SettingsService.Save();
        string pocket = ServiceHelper.UpdateDirectory;
        string settings = ServiceHelper.SettingsDirectory;
        ServiceHelper.Initialize(pocket, settings);
        ServiceHelper.SettingsService.Config.use_local_announcements = true;
    }

    [Fact]
    public void Announcement_ShowsUntilSeen()
    {
        Start(Announcement("Hello"));

        var pending = Program.PendingAnnouncement();
        pending.Should().NotBeNull();
        pending.message.Should().Be("Hello");

        Program.MarkAnnouncementSeen(pending);
        Restart();

        Program.PendingAnnouncement().Should().BeNull();
    }

    [Fact]
    public void Announcement_EditedText_ShowsAgain()
    {
        Start(Announcement("Hello"));
        Program.MarkAnnouncementSeen(Program.PendingAnnouncement());

        File.WriteAllText(Path.Combine(_fx.WorkDir, "announcements.json"), Announcement("Hello again"));
        Restart();

        Program.PendingAnnouncement()?.message.Should().Be("Hello again");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{ }")]
    [InlineData("""{ "announcement": { "title": "Notice", "message": "  " } }""")]
    [InlineData("not json")]
    public void Announcement_MissingOrEmpty_IsNone(string json)
    {
        Start(json);

        Program.PendingAnnouncement().Should().BeNull();
        Program.HasUnsentPluginSuggestions().Should().BeFalse();
    }

    [Fact]
    public void Suggestion_Declined_IsNotOfferedAgain()
    {
        Start("""{ "suggested_plugins": [ { "plugin": "builder", "message": "Try it." } ] }""");
        var asked = new List<string>();

        Program.HasUnsentPluginSuggestions().Should().BeTrue();
        Program.OfferPluginSuggestions(q => { asked.Add(q); return false; }, null, _ => { });

        asked.Should().ContainSingle().Which.Should().Contain("Try it.").And.Contain("pupdate plugins -i builder");

        Restart();
        Program.HasUnsentPluginSuggestions().Should().BeFalse();
        Program.OfferPluginSuggestions(q => { asked.Add(q); return false; }, null, _ => { });
        asked.Should().HaveCount(1);
    }

    [Fact]
    public void Suggestion_NotInCatalog_StaysUnsent()
    {
        Start("""{ "suggested_plugins": [ { "plugin": "builder" } ] }""", """{ "plugins": [] }""");
        bool asked = false;

        Program.OfferPluginSuggestions(_ => asked = true, null, _ => { });

        asked.Should().BeFalse();
        Program.HasUnsentPluginSuggestions().Should().BeTrue("it should be offered once it's in the catalog");
    }

    [Fact]
    public void Suggestion_AlreadyInstalled_IsSkippedAndRemembered()
    {
        Start("""{ "suggested_plugins": [ { "plugin": "builder" } ] }""");
        string dir = Path.Combine(ServiceHelper.PluginsDirectory, "owner.builder");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "plugin.json"), """{ "name": "Builder" }""");
        File.WriteAllBytes(Path.Combine(dir, "plugin.wasm"), new byte[] { 0 });
        bool asked = false;

        Program.OfferPluginSuggestions(_ => asked = true, null, _ => { });

        asked.Should().BeFalse();
        Program.HasUnsentPluginSuggestions().Should().BeFalse();
    }

    private void StubBuilderRelease()
    {
        string release = $$"""
        {
          "tag_name": "v1",
          "assets": [
            { "name": "plugin.wasm", "browser_download_url": "{{_mock.BaseUrl}}/dl/plugin.wasm" },
            { "name": "plugin.json", "browser_download_url": "{{_mock.BaseUrl}}/dl/plugin.json" }
          ]
        }
        """;

        _mock.Server.Given(Request.Create().WithPath("/repos/owner/builder/releases/latest").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(release));
        _mock.Server.Given(Request.Create().WithPath("/dl/plugin.wasm").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(new byte[] { 0, 0x61, 0x73, 0x6d }));
        _mock.Server.Given(Request.Create().WithPath("/dl/plugin.json").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("""{ "name": "Builder" }"""));
    }

    [Theory]
    [InlineData(""", "run_on_update": "after" """, true)]
    [InlineData("", false)]
    public void Suggestion_Accepted_InstallsAndSetsAutoRunOnlyWhenAsked(string extra, bool autoRun)
    {
        StubBuilderRelease();
        Start($$"""{ "suggested_plugins": [ { "plugin": "builder"{{extra}} } ] }""");
        string asked = null;
        string afterInstall = null;

        Program.OfferPluginSuggestions(q => { asked = q; return true; }, slug => afterInstall = slug, _ => { });

        afterInstall.Should().Be("owner/builder");
        var installed = ServiceHelper.PluginService.FindByRepo("owner/builder");
        installed.Should().NotBeNull();

        var settings = ServiceHelper.SettingsService.GetPluginSettings(installed.DirectoryName);
        settings.run_on_update.Should().Be(autoRun);

        if (autoRun)
        {
            settings.phase.Should().Be(PluginPhase.after);
            asked.Should().Contain("run automatically during Update All (after cores)");
        }
        else
        {
            asked.Should().NotContain("automatically");
        }
    }

    [Theory]
    [InlineData("one two three four", 9, "one two\nthree\nfour")]
    [InlineData("a\nbb cc", 4, "a\nbb\ncc")]
    [InlineData("averyveryverylongword x", 5, "averyveryverylongword\nx")]
    public void WrapText_WrapsAtWordBoundaries(string text, int width, string expected)
    {
        Program.WrapText(text, width).Should().Be(expected);
    }
}
