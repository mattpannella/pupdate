using Newtonsoft.Json;

namespace Pannella.Models.Plugins;

public class PluginPathSpec
{
    public const string ACCESS_READ = "read";
    public const string ACCESS_READWRITE = "readwrite";

    [JsonProperty("description")]
    public string Description { get; set; }

    [JsonProperty("required")]
    public bool Required { get; set; }

    [JsonProperty("access")]
    public string Access { get; set; } = ACCESS_READ;

    [JsonIgnore]
    public bool ReadWrite => string.Equals(Access, ACCESS_READWRITE, StringComparison.OrdinalIgnoreCase);
}
