// ReSharper disable InconsistentNaming
// ReSharper disable CollectionNeverUpdated.Global

using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Pannella.Models.Settings;

namespace Pannella.Models.Announcements;

public class Announcements
{
    public Announcement announcement { get; set; }
    public List<PluginSuggestion> suggested_plugins { get; set; } = new();
}

public class Announcement
{
    public string title { get; set; }
    public string message { get; set; }

    [JsonIgnore]
    public string Fingerprint =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{title}\n{message}")))[..16].ToLowerInvariant();
}

public class PluginSuggestion
{
    public string plugin { get; set; }
    public string message { get; set; }

    [JsonConverter(typeof(StringEnumConverter))]
    public PluginPhase? run_on_update { get; set; }
}
