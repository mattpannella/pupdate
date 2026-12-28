using Newtonsoft.Json;
using Pannella.Models.Announcements;

namespace Pannella.Services;

public partial class CoresService
{
    private const string ANNOUNCEMENTS_END_POINT = "https://raw.githubusercontent.com/mattpannella/pupdate/main/announcements.json";
    private const string ANNOUNCEMENTS_FILE = "announcements.json";

    private static Announcements announcements;

    public Announcements Announcements
    {
        get
        {
            if (announcements == null)
            {
                try
                {
                    string json = this.GetServerJsonFile(
                        this.settingsService.Config.use_local_announcements,
                        ANNOUNCEMENTS_FILE,
                        ANNOUNCEMENTS_END_POINT);

                    if (!string.IsNullOrWhiteSpace(json))
                        announcements = JsonConvert.DeserializeObject<Announcements>(json);
                }
                catch (Exception ex)
                {
                    WriteMessage($"Couldn't load {ANNOUNCEMENTS_FILE}: {ex.Message}");
                }

                announcements ??= new Announcements();
                announcements.suggested_plugins ??= new List<PluginSuggestion>();
            }

            return announcements;
        }
    }
}
