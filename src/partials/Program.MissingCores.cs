using Pannella.Helpers;
using Pannella.Models.OpenFPGA_Cores_Inventory.V3;

namespace Pannella;

internal static partial class Program
{
    // Longer lists of new cores are summarised instead of printed.
    private const int NEW_CORES_LIST_LIMIT = 15;

    private static void CheckForMissingCores(bool skipNewCorePrompt, bool useTui = false)
    {
        if (FirstRunCoreSetupNeeded() && !AssumeYes)
        {
            // The full-screen UI asks the same question in a dialog once it opens.
            if (!useTui)
            {
                RunClassicFirstRunCoreSetup();
                ServiceHelper.ReloadSettings();
            }

            return;
        }

        if (ServiceHelper.SettingsService.GetMissingCores().Any())
        {
            // The full-screen UI asks in a dialog once it opens.
            if (useTui && AskForNewCores())
            {
                return;
            }

            Console.WriteLine("\nNew cores found since the last run.");
            AskAboutNewCores();

            if (useTui && AskForNewCores())
            {
                ServiceHelper.SettingsService.Save();
                return;
            }

            string downloadNewCores = ServiceHelper.SettingsService.Config.download_new_cores?.ToLowerInvariant();

            switch (downloadNewCores)
            {
                case "yes":
                    Console.WriteLine("The following cores have been enabled:");
                    PrintCoreList(ServiceHelper.SettingsService.GetMissingCores());

                    ServiceHelper.SettingsService.EnableMissingCores();
                    ServiceHelper.SettingsService.Save();
                    break;

                case "no":
                    Console.WriteLine("The following cores have been disabled:");
                    PrintCoreList(ServiceHelper.SettingsService.GetMissingCores());

                    ServiceHelper.SettingsService.DisableMissingCores();
                    ServiceHelper.SettingsService.Save();
                    break;

                default:
                    if (skipNewCorePrompt)
                    {
                        Console.WriteLine("Leaving them unselected. Run without --skip-update to choose them.");
                        break;
                    }

                    var missing = ServiceHelper.SettingsService.GetMissingCores().ToList();
                    var results = ShowCoresMenu(missing, "New cores are available!", true, true);

                    // The menu only reports toggled cores; the rest keep their initial state.
                    ApplyNewCoreChoices(missing
                        .Where(c => results.TryGetValue(c.id, out bool on)
                            ? on
                            : !ServiceHelper.SettingsService.GetCoreSettings(c.id).skip)
                        .Select(c => c.id)
                        .ToHashSet());
                    break;
            }

            // Is reloading the settings file necessary?
            ServiceHelper.ReloadSettings();
        }
    }

    private static bool AskForNewCores() =>
        ServiceHelper.SettingsService.Config.download_new_cores?.ToLowerInvariant() is not (null or "yes" or "no");

    internal static bool NewCoresPromptNeeded() =>
        !FirstRunCoreSetupNeeded() && AskForNewCores() && ServiceHelper.SettingsService.GetMissingCores().Count > 0;

    // Enables the chosen new cores and disables the rest.
    internal static void ApplyNewCoreChoices(ICollection<string> chosen)
    {
        var settings = ServiceHelper.SettingsService;

        foreach (Core core in settings.GetMissingCores())
        {
            if (chosen.Contains(core.id))
                settings.EnableCore(core.id);
            else
                settings.DisableCore(core.id);
        }

        settings.ClearMissingCores();
        settings.Save();
    }

    private static void PrintCoreList(List<Core> cores)
    {
        foreach (Core core in cores.Take(NEW_CORES_LIST_LIMIT))
        {
            Console.WriteLine($"- {core.id}");
        }

        if (cores.Count > NEW_CORES_LIST_LIMIT)
        {
            Console.WriteLine($"...and {cores.Count - NEW_CORES_LIST_LIMIT} more.");
        }
    }
}
