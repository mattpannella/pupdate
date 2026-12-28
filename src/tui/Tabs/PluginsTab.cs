using System.Collections.Generic;
using System.Linq;
using Pannella.Helpers;
using Pannella.Models.Plugins;
using Pannella.Models.Settings;
using Pannella.Services;

namespace Pannella.TUI;

/// <summary>
/// Plugins tab. Dynamic: one row per installed plugin (Enter opens its menu: run, auto-run during
/// Update All, folders, check for update, uninstall) plus the add/update actions. Rebuilds after any change.
/// </summary>
public sealed class PluginsTab : ActionMenuTab
{
    public PluginsTab(TuiContext context) : base(context, "Plugins")
    {
        Rebuild();
    }

    /// <summary>Re-discover and rebuild the list (e.g. when the tab is opened).</summary>
    public void Refresh() => Rebuild();

    private void Rebuild()
    {
        ClearActions();

        var plugins = ServiceHelper.PluginService.Discover();

        foreach (var plugin in plugins)
        {
            var descriptor = plugin;
            AddAction($"Plugin: {descriptor.DisplayName}{AutoSuffix(descriptor)}", () => ShowPluginMenu(descriptor));
        }

        if (plugins.Count == 0)
        {
            AddAction("(no plugins installed)", () =>
                TuiApp.PostStatus($"No plugins installed in {ServiceHelper.PluginsDirectory}."));
        }

        AddAction("Browse plugin catalog…", BrowseCatalog);
        AddAction("Install from GitHub…", InstallFromGithub);
        AddAction("Check for plugin updates", () => CheckForUpdates(null));
    }

    private static string AutoSuffix(PluginDescriptor plugin)
    {
        if (!plugin.Supported)
            return "  (needs a newer pupdate)";

        var settings = ServiceHelper.SettingsService.GetPluginSettings(plugin.DirectoryName);

        return settings.run_on_update ? $"  (runs {settings.phase} cores in Update All)" : string.Empty;
    }

    private static string AutoRunState(PluginDescriptor plugin)
    {
        var settings = ServiceHelper.SettingsService.GetPluginSettings(plugin.DirectoryName);

        return settings.run_on_update ? $"{settings.phase} cores" : "off";
    }

    private void ShowPluginMenu(PluginDescriptor descriptor)
    {
        var items = new List<(string, Action)>
        {
            ("Run now", () => RunNow(descriptor)),
            ($"Run during Update All: {AutoRunState(descriptor)}", () => ConfigureAutoRun(descriptor)),
        };

        if (descriptor.Paths.Count > 0)
            items.Add(("Folders…", () => ConfigureFolders(descriptor)));

        items.Add(("Check for update", () => CheckForUpdates(descriptor)));
        items.Add(("Uninstall", () => UninstallPlugin(descriptor)));

        SubMenuDialog.Show(descriptor.DisplayName, items.ToArray());
    }

    private void AfterInstall(bool installed, string repoSpec)
    {
        if (installed)
            OfferFolders(repoSpec);

        Rebuild();
    }

    internal static void OfferFolders(string repoSpec)
    {
        var descriptor = ServiceHelper.PluginService.FindByRepo(repoSpec);

        if (descriptor is not { Paths.Count: > 0 })
            return;

        Terminal.Gui.Views.MessageBox.Query(TuiHost.App, descriptor.DisplayName,
            FoldersIntro(descriptor) + "\n\nCancel a folder to skip it.", "_OK");

        foreach (string name in descriptor.Paths.Keys)
            PromptForFolder(descriptor, name);
    }

    private static string FoldersIntro(PluginDescriptor descriptor) =>
        $"{descriptor.DisplayName} can use these folders on this computer:\n" +
        string.Join("\n", descriptor.Paths.Select(p =>
            $"  {p.Key}: {p.Value.Description} ({(p.Value.Required ? "required" : "optional")})")) +
        $"\n\nYou can change them later in the Plugins tab: {descriptor.DisplayName} > Folders…";

    private static void RunNow(PluginDescriptor descriptor)
    {
        var missing = PluginService.MissingRequiredPaths(descriptor);

        if (missing.Count > 0)
        {
            Terminal.Gui.Views.MessageBox.Query(TuiHost.App, descriptor.DisplayName,
                FoldersIntro(descriptor) + "\n\nThe required ones must be set before it can run.", "_OK");
        }

        foreach (string name in missing)
        {
            if (!PromptForFolder(descriptor, name))
            {
                TuiApp.PostStatus($"{descriptor.DisplayName} needs the '{name}' folder set before it can run.");
                return;
            }
        }

        PluginRunModal.Run(descriptor.DisplayName, () => ServiceHelper.PluginService.Run(descriptor));
    }

    private static void ConfigureFolders(PluginDescriptor descriptor)
    {
        while (true)
        {
            var names = descriptor.Paths.Keys.ToList();
            int? index = SelectDialog.Show($"{descriptor.DisplayName} Folders", "Choose a folder to set or change:",
                names.Select(name => Program.PluginPathLabel(descriptor, name)).ToList());

            if (index == null)
                return;

            string name = names[index.Value];

            if (ServiceHelper.SettingsService.GetPluginPath(descriptor.DirectoryName, name) == null)
            {
                PromptForFolder(descriptor, name);
                continue;
            }

            int? action = SelectDialog.Show($"{descriptor.DisplayName}: {name}", Program.PluginPathLabel(descriptor, name),
                new[] { "Choose a different folder…", "Clear it" });

            if (action == 0)
                PromptForFolder(descriptor, name);
            else if (action == 1)
                TuiApp.PostStatus(Program.AssignPluginFolder(descriptor, name, null));
        }
    }

    // Returns true when a valid folder was saved.
    private static bool PromptForFolder(PluginDescriptor descriptor, string name)
    {
        var spec = descriptor.Paths[name];
        string folder = FolderPickerDialog.Show(
            $"{descriptor.DisplayName}: {name} - {spec.Description} " +
            $"({(spec.Required ? "required" : "optional")}, {(spec.ReadWrite ? "read/write" : "read-only")})",
            ServiceHelper.SettingsService.GetPluginPath(descriptor.DirectoryName, name));

        if (folder == null)
            return false;

        TuiApp.PostStatus(Program.AssignPluginFolder(descriptor, name, folder));

        return Program.ResolveFolderInput(folder) != null;
    }

    private void BrowseCatalog()
    {
        Context.RunBackground(null, () =>
        {
            var catalog = ServiceHelper.CoresService.PluginCatalogList;

            if (catalog.Count == 0)
            {
                TuiApp.PostStatus("The plugin catalog is empty or could not be loaded.");
                return;
            }

            var installed = catalog
                .Select(entry => ServiceHelper.PluginService.FindByRepo(entry.Slug) != null)
                .ToList();

            TuiHost.Invoke(() => ShowCatalog(catalog, installed));
        });
    }

    private void ShowCatalog(List<PluginCatalogEntry> catalog, List<bool> installed)
    {
        var labels = catalog
            .Select((entry, i) => $"{(installed[i] ? "[installed] " : string.Empty)}{entry.name}" +
                                  (string.IsNullOrEmpty(entry.author) ? string.Empty : $" - {entry.author}"))
            .ToList();

        int? index = SelectDialog.Show("Plugin Catalog", "Select a plugin:", labels);

        if (index == null)
        {
            return;
        }

        var selected = catalog[index.Value];
        var links = new List<string> { selected.RepoUrl };
        links.AddRange(selected.links);

        string description = selected.description ?? string.Empty;

        description += selected.requires_input
            ? $"\n\nAsks questions when run (unattended runs skip it). Suggested phase: {selected.SuggestedPhase ?? PluginPhase.after} cores."
            : $"\n\nRuns without input. Suggested phase: {selected.SuggestedPhase ?? PluginPhase.after} cores.";

        if (installed[index.Value])
        {
            DetailsConfirmModal.Confirm(selected.name, description, links, "_OK");
            return;
        }

        if (!DetailsConfirmModal.Confirm(selected.name, description, links))
        {
            TuiApp.PostStatus($"{selected.name} not installed.");
            return;
        }

        Context.RunBackground(null, () =>
        {
            TuiApp.PostStatus($"Installing plugin {selected.Slug}...");
            bool installed = ServiceHelper.PluginService.InstallFromGithub(selected.Slug);
            TuiHost.Invoke(() => AfterInstall(installed, selected.Slug));
        });
    }

    private void InstallFromGithub()
    {
        string spec = TuiPrompts.PromptText("Install Plugin",
            "GitHub repo (owner/repo) or full URL:");

        if (string.IsNullOrWhiteSpace(spec))
        {
            TuiApp.PostStatus("Plugin install cancelled.");
            return;
        }

        Context.RunBackground(null, () =>
        {
            TuiApp.PostStatus($"Installing plugin from {spec.Trim()}...");
            bool installed = ServiceHelper.PluginService.InstallFromGithub(spec.Trim());
            TuiApp.PostStatus("Plugin install complete.");
            TuiHost.Invoke(() => AfterInstall(installed, spec.Trim()));
        });
    }

    private void ConfigureAutoRun(PluginDescriptor descriptor)
    {
        var settingsService = ServiceHelper.SettingsService;
        var current = settingsService.GetPluginSettings(descriptor.DirectoryName);
        int currentIndex = !current.run_on_update ? 0 : current.phase == PluginPhase.before ? 1 : 2;

        var options = new List<string>
        {
            "Off",
            "Before cores (for plugins that fetch license keys)",
            "After cores (everything else)"
        };
        options[currentIndex] += "  (current)";

        int? choice = SelectDialog.Show(descriptor.DisplayName,
            "Run this plugin automatically during 'Update All'?", options);

        if (choice == null)
        {
            return;
        }

        switch (choice.Value)
        {
            case 1:
                settingsService.SetPluginAutoRun(descriptor.DirectoryName, descriptor.Repo, true, PluginPhase.before);
                break;
            case 2:
                settingsService.SetPluginAutoRun(descriptor.DirectoryName, descriptor.Repo, true, PluginPhase.after);
                break;
            default:
                settingsService.SetPluginAutoRun(descriptor.DirectoryName, null, false);
                break;
        }

        settingsService.Save();
        TuiApp.PostStatus(choice.Value == 0
            ? $"{descriptor.DisplayName}: won't run during Update All."
            : $"{descriptor.DisplayName}: runs {(choice.Value == 1 ? "before" : "after")} cores during Update All.");
        Rebuild();
    }

    private void CheckForUpdates(PluginDescriptor only)
    {
        Context.RunBackground(null, () =>
        {
            var managed = (only != null ? new List<PluginDescriptor> { only } : ServiceHelper.PluginService.Discover())
                .Where(p => !string.IsNullOrEmpty(p.Repo))
                .ToList();

            if (managed.Count == 0)
            {
                TuiApp.PostStatus(only != null
                    ? $"{only.DisplayName} has no recorded GitHub repo to check."
                    : "No plugins have a recorded GitHub repo to check.");
                return;
            }

            int updated = 0;

            foreach (var plugin in managed)
            {
                TuiApp.PostStatus($"Checking {plugin.DisplayName} ({plugin.Repo})...");
                var newTag = ServiceHelper.PluginService.CheckForUpdate(plugin);

                if (newTag != null)
                {
                    TuiApp.PostStatus($"  {plugin.DisplayName}: {plugin.InstalledTag} → {newTag}; updating...");
                    ServiceHelper.PluginService.Update(plugin);
                    updated++;
                }
            }

            TuiApp.PostStatus(updated == 0
                ? (only != null ? $"{only.DisplayName} is up to date." : "All plugins up to date.")
                : $"Updated {updated} plugin(s).");

            if (updated > 0)
            {
                TuiHost.Invoke(Rebuild);
            }
        });
    }

    private void UninstallPlugin(PluginDescriptor descriptor)
    {
        if (!TuiPrompts.Confirm(App, "Uninstall Plugin", $"Uninstall '{descriptor.DisplayName}'?"))
        {
            return;
        }

        Context.RunBackground(null, () =>
        {
            ServiceHelper.PluginService.Uninstall(descriptor);
            ServiceHelper.SettingsService.RemovePluginSettings(descriptor.DirectoryName);
            ServiceHelper.SettingsService.Save();
            TuiApp.PostStatus($"Uninstalled {descriptor.DisplayName}.");
            TuiHost.Invoke(Rebuild);
        });
    }
}
