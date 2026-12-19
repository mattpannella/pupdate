using System.Collections.Generic;
using System.Linq;
using Pannella.Helpers;

namespace Pannella.TUI;

/// <summary>
/// New cores since the last run, with download_new_cores set to "ask". New ones start unchecked.
/// Closing the dialog leaves them undecided, so they're asked about again next launch.
/// </summary>
internal static class NewCoresDialog
{
    public static void ShowIfNeeded()
    {
        if (!Program.NewCoresPromptNeeded())
        {
            return;
        }

        var cores = ServiceHelper.SettingsService.GetMissingCores().ToList();
        string message = cores.Count == 1
            ? "A new core is available. Check it to install it:"
            : $"{cores.Count} new cores are available. Check the ones you want to install:";

        var marked = ChecklistDialog.Show("New Cores", message, CoreSelectorDialog.Labels(cores),
            i => !ServiceHelper.SettingsService.GetCoreSettings(cores[i].id).skip, "Save",
            categories: CoreSelectorDialog.PlatformKeys(cores), categoryDisplay: CoreSelectorDialog.PlatformDisplay(cores),
            categoryLabel: "Platform");

        if (marked == null)
        {
            TuiApp.PostStatus("New cores left unselected. You'll be asked again next launch.");
            return;
        }

        Program.ApplyNewCoreChoices(marked.Select(i => cores[i].id).ToHashSet());
        TuiApp.PostStatus($"Enabled {marked.Count} of {cores.Count} new cores.");
    }
}
