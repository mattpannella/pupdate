using Newtonsoft.Json;

namespace Pannella.Models.Plugins;

// Mirrors the plugin.json sidecar shape defined by pocket-plugin's demo_host.
public class PluginManifest
{
    [JsonProperty("name")]
    public string Name { get; set; }

    [JsonProperty("description")]
    public string Description { get; set; }

    [JsonProperty("logo_url")]
    public string LogoUrl { get; set; }

    [JsonProperty("allowed_hosts")]
    public List<string> AllowedHosts { get; set; } = new();

    // Missing means 1.
    [JsonProperty("spec_version")]
    public int? SpecVersion { get; set; }

    [JsonProperty("paths")]
    public Dictionary<string, PluginPathSpec> Paths { get; set; }
}
