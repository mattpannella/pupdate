using FluentAssertions;
using Pannella.Models.Plugins;
using Pannella.Services;
using Pannella.Tests.Fixtures;

namespace Pannella.Tests.Unit.Services;

public class PluginServiceTests : IClassFixture<TempDirectoryFixture>
{
    private readonly TempDirectoryFixture _temp;

    public PluginServiceTests(TempDirectoryFixture temp)
    {
        _temp = temp;
    }

    [Theory]
    [InlineData("owner/repo", "owner", "repo")]
    [InlineData("https://github.com/owner/repo", "owner", "repo")]
    [InlineData("http://github.com/owner/repo.git", "owner", "repo")]
    [InlineData("https://github.com/owner/repo/", "owner", "repo")]
    [InlineData("  owner/my-plugin.v2  ", "owner", "my-plugin.v2")]
    public void TryParseRepoSpec_ParsesSlugsAndUrls(string spec, string owner, string repo)
    {
        PluginService.TryParseRepoSpec(spec, out string o, out string r).Should().BeTrue();
        o.Should().Be(owner);
        r.Should().Be(repo);
        PluginService.NormalizeRepoSlug(spec).Should().Be($"{owner}/{repo}");
        PluginService.DirectoryNameFor(spec).Should().Be($"{owner}.{repo}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("just-a-name")]
    [InlineData("https://gitlab.com/owner/repo")]
    [InlineData("owner/repo/extra")]
    public void TryParseRepoSpec_RejectsInvalid(string spec)
    {
        PluginService.TryParseRepoSpec(spec, out _, out _).Should().BeFalse();
        PluginService.NormalizeRepoSlug(spec).Should().BeNull();
        PluginService.DirectoryNameFor(spec).Should().BeNull();
    }

    private (string pluginsDir, PluginService svc) NewSvc()
    {
        string root = Path.Combine(_temp.Path, "plugins-" + Guid.NewGuid().ToString("N"));
        string pluginsDir = Path.Combine(root, "plugins");
        Directory.CreateDirectory(pluginsDir);
        var svc = new PluginService(pluginsDir, Path.Combine(root, "pocket"), Path.Combine(root, "data"));
        return (pluginsDir, svc);
    }

    private static void WritePlugin(string pluginsDir, string dirName, string name, string repo = null, string tag = null)
    {
        string dir = Path.Combine(pluginsDir, dirName);
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "plugin.wasm"), new byte[] { 0, 0x61, 0x73, 0x6d });
        File.WriteAllText(Path.Combine(dir, "plugin.json"), $$"""{ "name": "{{name}}", "allowed_hosts": [] }""");

        if (repo != null)
        {
            File.WriteAllText(Path.Combine(dir, "installed.json"),
                $$"""{ "repo": "{{repo}}", "release_tag": "{{tag ?? "v1"}}", "installed_at": "2026-01-01T00:00:00Z" }""");
        }
    }

    [Fact]
    public void Discover_ReadsManifestAndInstallInfo_SortedByName()
    {
        var (pluginsDir, svc) = NewSvc();
        WritePlugin(pluginsDir, "zeta.plugin", "Zeta", "zeta/plugin", "v3");
        WritePlugin(pluginsDir, "alpha.plugin", "Alpha");
        Directory.CreateDirectory(Path.Combine(pluginsDir, "broken"));

        var plugins = svc.Discover();

        plugins.Select(p => p.DisplayName).Should().ContainInOrder("Alpha", "Zeta");
        plugins.Should().HaveCount(2, "a folder without plugin.wasm/plugin.json is skipped");
        plugins[1].Repo.Should().Be("zeta/plugin");
        plugins[1].InstalledTag.Should().Be("v3");
        plugins[1].DirectoryName.Should().Be("zeta.plugin");
        plugins[0].Repo.Should().BeNull();
    }

    [Fact]
    public void FindByRepo_MatchesInstalledRepo_CaseInsensitive()
    {
        var (pluginsDir, svc) = NewSvc();
        WritePlugin(pluginsDir, "custom-dir", "Custom", "Owner/Repo");

        svc.FindByRepo("https://github.com/owner/repo")!.DisplayName.Should().Be("Custom");
        svc.FindByRepo("other/thing").Should().BeNull();
        svc.FindByRepo("not a repo").Should().BeNull();
    }

    [Fact]
    public void FindByRepo_FallsBackToDirectoryName_WhenNoInstallInfo()
    {
        var (pluginsDir, svc) = NewSvc();
        WritePlugin(pluginsDir, "owner.repo", "Hand Copied");

        svc.FindByRepo("owner/repo")!.DisplayName.Should().Be("Hand Copied");
    }

    [Fact]
    public void FindByName_MatchesDisplayNameOrDirectory()
    {
        var (pluginsDir, svc) = NewSvc();
        WritePlugin(pluginsDir, "owner.repo", "My Plugin");

        svc.FindByName("my plugin")!.DirectoryName.Should().Be("owner.repo");
        svc.FindByName("OWNER.REPO")!.DisplayName.Should().Be("My Plugin");
        svc.FindByName("nope").Should().BeNull();
        svc.FindByName(null).Should().BeNull();
    }

    [Fact]
    public void Run_MissingWasm_ReturnsNotFound()
    {
        var (_, svc) = NewSvc();

        svc.Run(new PluginDescriptor { WasmPath = "/does/not/exist.wasm", DisplayName = "x" }).Should().Be(PluginRunResult.NotFound);
        svc.Run(null).Should().Be(PluginRunResult.NotFound);
    }

    [Fact]
    public void Discover_MissingPluginsDirectory_ReturnsEmpty()
    {
        var svc = new PluginService(Path.Combine(_temp.Path, "nope"), _temp.Path, _temp.Path);

        svc.Discover().Should().BeEmpty();
    }

    private static PluginDescriptor WithPaths(params (string name, bool required, string access)[] paths) => new()
    {
        DirectoryName = "owner.repo",
        DisplayName = "Test",
        Paths = paths.ToDictionary(p => p.name,
            p => new PluginPathSpec { Description = p.name + " folder", Required = p.required, Access = p.access })
    };

    [Theory]
    [InlineData("mame", "read", null)]
    [InlineData("sync.folder-1", "readwrite", null)]
    [InlineData("pocket", "read", "reserved")]
    [InlineData("Host", "read", "reserved")]
    [InlineData("../up", "read", "plain folder name")]
    [InlineData("a/b", "read", "plain folder name")]
    [InlineData("mame", "write", "unknown access")]
    public void ValidatePaths_EnforcesSpecRules(string name, string access, string error)
    {
        var paths = new Dictionary<string, PluginPathSpec>
        {
            [name] = new() { Description = "A folder", Access = access }
        };

        string result = PluginService.ValidatePaths(paths);

        if (error == null)
            result.Should().BeNull();
        else
            result.Should().Contain(error);
    }

    [Fact]
    public void ValidatePaths_RequiresDescription()
    {
        PluginService.ValidatePaths(new Dictionary<string, PluginPathSpec> { ["mame"] = new() })
            .Should().Contain("description");
    }

    [Fact]
    public void Discover_ReadsPaths_AndSkipsPluginsWithInvalidPaths()
    {
        var (pluginsDir, svc) = NewSvc();
        WritePlugin(pluginsDir, "good.plugin", "Good");
        File.WriteAllText(Path.Combine(pluginsDir, "good.plugin", "plugin.json"),
            """{ "name": "Good", "runtime_version": 2, "paths": { "mame": { "description": "Your MAME ROM folder" } } }""");
        WritePlugin(pluginsDir, "bad.plugin", "Bad");
        File.WriteAllText(Path.Combine(pluginsDir, "bad.plugin", "plugin.json"),
            """{ "name": "Bad", "runtime_version": 2, "paths": { "pocket": { "description": "Nope" } } }""");

        var plugins = svc.Discover();

        plugins.Should().ContainSingle().Which.DisplayName.Should().Be("Good");
        var mame = plugins[0].Paths["mame"];
        mame.Required.Should().BeFalse();
        mame.ReadWrite.Should().BeFalse("access defaults to read");
    }

    [Fact]
    public void MissingRequiredPaths_IgnoresOptional_AndTreatsMissingFoldersAsUnset()
    {
        string existing = Directory.CreateDirectory(Path.Combine(_temp.Path, "f-" + Guid.NewGuid().ToString("N"))).FullName;
        var plugin = WithPaths(("mame", false, "read"), ("sync", true, "readwrite"), ("other", true, "read"));
        var saved = new Dictionary<string, string> { ["sync"] = existing, ["other"] = "/does/not/exist" };

        PluginService.MissingRequiredPaths(plugin, n => saved.GetValueOrDefault(n))
            .Should().BeEquivalentTo(new[] { "other" });
    }

    [Fact]
    public void AddAssignedPaths_MountsReadOnlyWithRoPrefix_AndSkipsUnset()
    {
        var (_, svc) = NewSvc();
        string mame = Directory.CreateDirectory(Path.Combine(_temp.Path, "mame-" + Guid.NewGuid().ToString("N"))).FullName;
        string sync = Directory.CreateDirectory(Path.Combine(_temp.Path, "sync-" + Guid.NewGuid().ToString("N"))).FullName;
        var plugin = WithPaths(("mame", false, "read"), ("sync", true, "readwrite"), ("unset", false, "read"));
        var saved = new Dictionary<string, string> { ["mame"] = mame, ["sync"] = sync };
        var manifest = new Extism.Sdk.Manifest();

        svc.AddAssignedPaths(manifest, plugin, n => saved.GetValueOrDefault(n));

        manifest.AllowedPaths.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["ro:" + mame] = "mame",
            [sync] = "sync"
        });
    }

    [Fact]
    public void Run_RequiredPathUnset_ReturnsMissingPaths()
    {
        var (pluginsDir, svc) = NewSvc();
        WritePlugin(pluginsDir, "needs.folder", "Needs Folder");
        File.WriteAllText(Path.Combine(pluginsDir, "needs.folder", "plugin.json"),
            """{ "name": "Needs Folder", "runtime_version": 2, "paths": { "sync": { "description": "Sync folder", "required": true, "access": "readwrite" } } }""");

        var plugin = svc.Discover().Single();

        svc.Run(plugin, unattended: true).Should().Be(PluginRunResult.MissingPaths);
    }

    private static void WriteManifest(string pluginsDir, string dirName, string json)
    {
        WritePlugin(pluginsDir, dirName, "placeholder");
        File.WriteAllText(Path.Combine(pluginsDir, dirName, "plugin.json"), json);
    }

    [Fact]
    public void Discover_MissingRuntimeVersion_IsV1_AndIgnoresPaths()
    {
        var (pluginsDir, svc) = NewSvc();
        WriteManifest(pluginsDir, "old.plugin",
            """{ "name": "Old", "paths": { "mame": { "description": "MAME" } } }""");

        var plugin = svc.Discover().Single();

        plugin.RuntimeVersion.Should().Be(1);
        plugin.Supported.Should().BeTrue();
        plugin.Paths.Should().BeEmpty("paths are a runtime version 2 feature");
    }

    [Fact]
    public void Discover_NewerRuntimeVersion_IsListedButUnsupported()
    {
        var (pluginsDir, svc) = NewSvc();
        WriteManifest(pluginsDir, "future.plugin",
            $$"""{ "name": "Future", "runtime_version": {{PluginService.SUPPORTED_RUNTIME_VERSION + 1}}, "paths": { "pocket": { } } }""");

        var plugin = svc.Discover().Single();

        plugin.Supported.Should().BeFalse();
        plugin.Paths.Should().BeEmpty();
        svc.Run(plugin, unattended: true).Should().Be(PluginRunResult.Unsupported);
    }

    [Fact]
    public void Discover_InvalidRuntimeVersion_IsSkipped()
    {
        var (pluginsDir, svc) = NewSvc();
        WriteManifest(pluginsDir, "zero.plugin", """{ "name": "Zero", "runtime_version": 0 }""");

        svc.Discover().Should().BeEmpty();
    }
}
