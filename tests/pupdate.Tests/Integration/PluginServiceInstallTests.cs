using FluentAssertions;
using Pannella.Services;
using Pannella.Tests.Fixtures;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace Pannella.Tests.Integration;

[Collection(HttpStateCollection.Name)]
public class PluginServiceInstallTests : IDisposable
{
    private readonly WireMockFixture _mock;
    private readonly string _origReleases;
    private readonly string _root;

    public PluginServiceInstallTests(WireMockFixture mock)
    {
        _mock = mock;
        _mock.Reset();
        _origReleases = GithubApiService.RELEASES;
        GithubApiService.RELEASES = _mock.BaseUrl + "/repos/{0}/{1}/releases";
        _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "plugin-install-" + Guid.NewGuid().ToString("N"))).FullName;
    }

    public void Dispose()
    {
        GithubApiService.RELEASES = _origReleases;

        try
        {
            Directory.Delete(_root, true);
        }
        catch
        {
            // best effort
        }
    }

    private PluginService NewSvc() =>
        new(Path.Combine(_root, "plugins"), Path.Combine(_root, "pocket"), Path.Combine(_root, "data"));

    private string PluginDir => Path.Combine(_root, "plugins", "owner.repo");

    private void StubRelease(string tag, string manifestJson)
    {
        string release = $$"""
        {
          "tag_name": "{{tag}}",
          "assets": [
            { "name": "plugin.wasm", "browser_download_url": "{{_mock.BaseUrl}}/dl/{{tag}}/plugin.wasm" },
            { "name": "plugin.json", "browser_download_url": "{{_mock.BaseUrl}}/dl/{{tag}}/plugin.json" }
          ]
        }
        """;

        _mock.Server
            .Given(Request.Create().WithPath("/repos/owner/repo/releases/latest").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(release));
        _mock.Server
            .Given(Request.Create().WithPath($"/dl/{tag}/plugin.wasm").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(new byte[] { 0, 0x61, 0x73, 0x6d }));
        _mock.Server
            .Given(Request.Create().WithPath($"/dl/{tag}/plugin.json").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(manifestJson));
    }

    [Fact]
    public void Install_SupportedRuntimeVersion_Installs()
    {
        StubRelease("v1", """{ "name": "Thing", "runtime_version": 2 }""");

        NewSvc().InstallFromGithub("owner/repo").Should().BeTrue();

        File.Exists(Path.Combine(PluginDir, "plugin.wasm")).Should().BeTrue();
        File.ReadAllText(Path.Combine(PluginDir, "plugin.json")).Should().Contain("\"runtime_version\": 2");
    }

    [Fact]
    public void Install_NewerRuntimeVersion_IsRefused()
    {
        StubRelease("v1", $$"""{ "name": "Thing", "runtime_version": {{PluginService.SUPPORTED_RUNTIME_VERSION + 1}} }""");

        NewSvc().InstallFromGithub("owner/repo").Should().BeFalse();

        Directory.Exists(PluginDir).Should().BeFalse();
    }

    [Fact]
    public void Update_ToNewerRuntimeVersion_KeepsInstalledVersion()
    {
        StubRelease("v1", """{ "name": "Thing" }""");
        var svc = NewSvc();
        svc.InstallFromGithub("owner/repo").Should().BeTrue();

        _mock.Reset();
        StubRelease("v2", $$"""{ "name": "Thing", "runtime_version": {{PluginService.SUPPORTED_RUNTIME_VERSION + 1}} }""");

        svc.Update(svc.Discover().Single()).Should().BeFalse();

        var installed = svc.Discover().Single();
        installed.InstalledTag.Should().Be("v1");
        installed.RuntimeVersion.Should().Be(1);
    }
}
