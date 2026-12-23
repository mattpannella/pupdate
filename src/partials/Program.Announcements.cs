using Pannella.Helpers;
using Pannella.Models.Announcements;

namespace Pannella;

internal static partial class Program
{
    internal static Announcement PendingAnnouncement()
    {
        var announcement = ServiceHelper.CoresService.Announcements.announcement;

        if (string.IsNullOrWhiteSpace(announcement?.message))
            return null;

        return announcement.Fingerprint == ServiceHelper.SettingsService.Config.seen_announcement
            ? null
            : announcement;
    }

    internal static void MarkAnnouncementSeen(Announcement announcement)
    {
        ServiceHelper.SettingsService.Config.seen_announcement = announcement.Fingerprint;
        ServiceHelper.SettingsService.Save();
    }

    internal static bool HasUnsentPluginSuggestions()
    {
        if (AssumeYes)
            return false;

        var sent = ServiceHelper.SettingsService.Config.suggested_plugins;

        return ServiceHelper.CoresService.Announcements.suggested_plugins.Any(s =>
            !string.IsNullOrWhiteSpace(s.plugin) &&
            !(sent?.Contains(s.plugin, StringComparer.OrdinalIgnoreCase) ?? false));
    }

    internal static void OfferPluginSuggestions(Func<string, bool> ask, Action<string> afterInstall,
        Action<string> log)
    {
        var settings = ServiceHelper.SettingsService;

        foreach (var suggestion in ServiceHelper.CoresService.Announcements.suggested_plugins)
        {
            if (string.IsNullOrWhiteSpace(suggestion.plugin) ||
                (settings.Config.suggested_plugins?.Contains(suggestion.plugin, StringComparer.OrdinalIgnoreCase) ?? false))
                continue;

            var entry = ServiceHelper.CoresService.GetPluginCatalogEntry(suggestion.plugin);

            if (entry == null)
                continue;

            if (ServiceHelper.PluginService.FindByRepo(entry.Slug) != null)
            {
                MarkPluginSuggested(suggestion.plugin);
                continue;
            }

            string message = string.IsNullOrWhiteSpace(suggestion.message) ? entry.description : suggestion.message;
            string autoRun = suggestion.run_on_update is { } when
                ? $" It will run automatically during Update All ({when} cores)."
                : "";
            bool install = ask($"{entry.name}\n\n{message}\n\nInstall it now?{autoRun} You can also install it later " +
                               $"from Plugins, or with: pupdate plugins -i {entry.id}");

            MarkPluginSuggested(suggestion.plugin);

            if (!install)
            {
                log($"Skipped installing {entry.name}. Install it any time with: pupdate plugins -i {entry.id}");
                continue;
            }

            if (!ServiceHelper.PluginService.InstallFromGithub(entry.Slug))
                continue;

            if (suggestion.run_on_update is { } phase &&
                ServiceHelper.PluginService.FindByRepo(entry.Slug) is { } installed)
            {
                settings.SetPluginAutoRun(installed.DirectoryName, installed.Repo, true, phase);
            }

            afterInstall?.Invoke(entry.Slug);
        }
    }

    private static void MarkPluginSuggested(string pluginId)
    {
        var config = ServiceHelper.SettingsService.Config;

        config.suggested_plugins ??= new List<string>();
        config.suggested_plugins.Add(pluginId);
        ServiceHelper.SettingsService.Save();
    }

    private static string ClassicLaunchMessage()
    {
        var announcement = PendingAnnouncement();

        if (announcement == null)
            return GetRandomSponsorLinks();

        MarkAnnouncementSeen(announcement);

        string title = string.IsNullOrWhiteSpace(announcement.title) ? "" : announcement.title + "\n";

        return title + WrapText(announcement.message, 80) + "\n";
    }

    internal static string WrapText(string text, int width)
    {
        var lines = new List<string>();

        foreach (string raw in (text ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
        {
            string line = string.Empty;

            foreach (string word in raw.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > width)
                {
                    lines.Add(line);
                    line = word;
                }
                else
                {
                    line = line.Length == 0 ? word : line + " " + word;
                }
            }

            lines.Add(line);
        }

        return string.Join("\n", lines);
    }
}
