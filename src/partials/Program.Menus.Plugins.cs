using ConsoleTools;
using Pannella.Helpers;
using Pannella.Models.Plugins;
using Pannella.Models.Settings;
using Pannella.Services;

namespace Pannella;

internal static partial class Program
{
    private static void DisplayPluginsMenu()
    {
        var plugins = ServiceHelper.PluginService.Discover();

        var menu = new ConsoleMenu()
            .Configure(c =>
            {
                c.Selector = "=>";
                c.EnableWriteTitle = false;
                c.EnableAlphabet = true;
                c.WriteHeaderAction = () =>
                {
                    Console.WriteLine("Plugins");
                    Console.WriteLine($"  ({ServiceHelper.PluginsDirectory})");
                };
                c.SelectedItemBackgroundColor = Console.ForegroundColor;
                c.SelectedItemForegroundColor = Console.BackgroundColor;
            });

        if (plugins.Count == 0)
        {
            Console.WriteLine();
            Console.WriteLine($"No plugins installed in: {ServiceHelper.PluginsDirectory}");
        }

        foreach (var plugin in plugins)
        {
            var descriptor = plugin;
            menu.Add(PluginMenuLabel(descriptor), () =>
            {
                if (PromptForMissingPluginFolders(descriptor))
                    ServiceHelper.PluginService.Run(descriptor);

                Pause();
            });
        }

        menu.Add("Browse plugin catalog...", BrowsePluginCatalogMenu);
        menu.Add("Install from GitHub...", InstallPluginFromGithub);
        menu.Add("Auto-run during Update All...", PluginAutoRunMenu);

        if (plugins.Any(p => p.Paths.Count > 0))
            menu.Add("Plugin folders...", PluginFoldersMenu);

        menu.Add("Check for updates", CheckAllPluginsForUpdates);
        menu.Add("Uninstall a plugin...", UninstallPluginMenu);
        menu.Add("Back", ConsoleMenu.Close);
        menu.Show();
    }

    private static string PluginMenuLabel(PluginDescriptor plugin)
    {
        if (!plugin.Supported)
            return $"Plugin: {plugin.DisplayName}  (needs a newer pupdate)";

        var settings = ServiceHelper.SettingsService.GetPluginSettings(plugin.DirectoryName);

        return settings.run_on_update
            ? $"Plugin: {plugin.DisplayName}  (runs {settings.phase} cores in Update All)"
            : $"Plugin: {plugin.DisplayName}";
    }

    private static void BrowsePluginCatalogMenu()
    {
        var catalog = ServiceHelper.CoresService.PluginCatalogList;

        if (catalog.Count == 0)
        {
            Console.WriteLine();
            Console.WriteLine("The plugin catalog is empty or could not be loaded.");
            Pause();
            return;
        }

        var menu = new ConsoleMenu()
            .Configure(c =>
            {
                c.Selector = "=>";
                c.EnableWriteTitle = false;
                c.EnableAlphabet = true;
                c.WriteHeaderAction = () => Console.WriteLine("Plugin catalog");
                c.SelectedItemBackgroundColor = Console.ForegroundColor;
                c.SelectedItemForegroundColor = Console.BackgroundColor;
            });

        foreach (var entry in catalog)
        {
            var catalogEntry = entry;
            bool installed = ServiceHelper.PluginService.FindByRepo(catalogEntry.Slug) != null;
            string label = installed ? $"{catalogEntry.name}  (installed)" : catalogEntry.name;

            menu.Add(label, thisMenu =>
            {
                Console.WriteLine();
                PrintPluginCatalogEntry(catalogEntry, installed);

                if (installed)
                {
                    Pause();
                    return;
                }

                if (AskYesNoQuestion("Would you like to install this?"))
                {
                    if (ServiceHelper.PluginService.InstallFromGithub(catalogEntry.Slug))
                        AskForPluginFoldersAfterInstall(catalogEntry.Slug, CLASSIC_FOLDERS_HINT);

                    Pause();
                    thisMenu.CloseMenu();
                }
            });
        }

        menu.Add("Back", ConsoleMenu.Close);
        menu.Show();
    }

    private static void PluginAutoRunMenu()
    {
        var plugins = ServiceHelper.PluginService.Discover();

        if (plugins.Count == 0)
        {
            Console.WriteLine();
            Console.WriteLine("No plugins installed.");
            Pause();
            return;
        }

        var settingsService = ServiceHelper.SettingsService;

        string Label(PluginDescriptor plugin)
        {
            var settings = settingsService.GetPluginSettings(plugin.DirectoryName);

            return settings.run_on_update
                ? $"[x] {plugin.DisplayName} - {settings.phase} cores"
                : $"[ ] {plugin.DisplayName}";
        }

        var menu = new ConsoleMenu()
            .Configure(c =>
            {
                c.Selector = "=>";
                c.EnableWriteTitle = false;
                c.EnableAlphabet = true;
                c.WriteHeaderAction = () =>
                {
                    Console.WriteLine("Auto-run during Update All. Enter cycles: off -> before cores -> after cores.");
                    Console.WriteLine("'before' is for plugins that fetch license keys; 'after' for everything else.");
                };
                c.SelectedItemBackgroundColor = Console.ForegroundColor;
                c.SelectedItemForegroundColor = Console.BackgroundColor;
                c.WriteItemAction = item => Console.Write("{0}", item.Name);
            });

        foreach (var plugin in plugins)
        {
            var descriptor = plugin;

            menu.Add(Label(descriptor), thisMenu =>
            {
                var current = settingsService.GetPluginSettings(descriptor.DirectoryName);

                if (!current.run_on_update)
                    settingsService.SetPluginAutoRun(descriptor.DirectoryName, descriptor.Repo, true, PluginPhase.before);
                else if (current.phase == PluginPhase.before)
                    settingsService.SetPluginAutoRun(descriptor.DirectoryName, descriptor.Repo, true, PluginPhase.after);
                else
                    settingsService.SetPluginAutoRun(descriptor.DirectoryName, null, false);

                thisMenu.CurrentItem.Name = Label(descriptor);
            });
        }

        menu.Add("Save", thisMenu => thisMenu.CloseMenu());
        menu.Show();

        settingsService.Save();
    }

    private const string CLASSIC_FOLDERS_HINT = "You can change them later from the Plugins menu: Plugin folders...";
    private static void AskForPluginFoldersAfterInstall(string repoSpec, string changeLaterHint)
    {
        var descriptor = ServiceHelper.PluginService.FindByRepo(repoSpec);

        if (descriptor == null || descriptor.Paths.Count == 0)
            return;

        Console.WriteLine();
        Console.WriteLine($"{descriptor.DisplayName} can use folders on this computer. Leave one empty to skip it.");
        Console.WriteLine(changeLaterHint);

        foreach (string name in descriptor.Paths.Keys)
            PromptForPluginFolder(descriptor, name);
    }

    private static bool PromptForMissingPluginFolders(PluginDescriptor descriptor)
    {
        var missing = PluginService.MissingRequiredPaths(descriptor);

        if (missing.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine($"{descriptor.DisplayName} needs folders set before it can run.");
            Console.WriteLine(CLASSIC_FOLDERS_HINT);
        }

        foreach (string name in missing)
        {
            if (!PromptForPluginFolder(descriptor, name))
            {
                Console.WriteLine($"{descriptor.DisplayName} needs the '{name}' folder set before it can run.");
                return false;
            }
        }

        return true;
    }

    private static bool PromptForPluginFolder(PluginDescriptor descriptor, string name)
    {
        var spec = descriptor.Paths[name];

        Console.WriteLine();
        Console.WriteLine($"{descriptor.DisplayName}: {name} ({(spec.ReadWrite ? "read/write" : "read-only")})");
        Console.WriteLine(spec.Description);
        Console.WriteLine($"Current: {ServiceHelper.SettingsService.GetPluginPath(descriptor.DirectoryName, name) ?? "(not set)"}");
        Console.WriteLine(spec.Required ? "Required to run the plugin." : "Optional.");
        Console.WriteLine("Enter a folder path, or leave empty to skip or clear it.");
        Console.Write("> ");

        string input = Console.ReadLine();
        Console.WriteLine(AssignPluginFolder(descriptor, name, input));

        return ResolveFolderInput(input) != null;
    }

    private static void PluginFoldersMenu()
    {
        var plugins = ServiceHelper.PluginService.Discover().Where(p => p.Paths.Count > 0).ToList();

        var menu = new ConsoleMenu()
            .Configure(c =>
            {
                c.Selector = "=>";
                c.EnableWriteTitle = false;
                c.EnableAlphabet = true;
                c.WriteHeaderAction = () => Console.WriteLine("Choose a folder to set or change:");
                c.SelectedItemBackgroundColor = Console.ForegroundColor;
                c.SelectedItemForegroundColor = Console.BackgroundColor;
                c.WriteItemAction = item => Console.Write("{0}", item.Name);
            });

        foreach (var plugin in plugins)
        {
            foreach (string pathName in plugin.Paths.Keys)
            {
                var descriptor = plugin;
                string name = pathName;

                menu.Add($"{descriptor.DisplayName} - {PluginPathLabel(descriptor, name)}", thisMenu =>
                {
                    PromptForPluginFolder(descriptor, name);
                    Pause();
                    thisMenu.CurrentItem.Name = $"{descriptor.DisplayName} - {PluginPathLabel(descriptor, name)}";
                });
            }
        }

        menu.Add("Back", ConsoleMenu.Close);
        menu.Show();
    }

    private static void UninstallPluginMenu()
    {
        var plugins = ServiceHelper.PluginService.Discover();

        if (plugins.Count == 0)
        {
            Console.WriteLine();
            Console.WriteLine("No plugins to uninstall.");
            Pause();
            return;
        }

        var menu = new ConsoleMenu()
            .Configure(c =>
            {
                c.Selector = "=>";
                c.EnableWriteTitle = false;
                c.EnableAlphabet = true;
                c.WriteHeaderAction = () => Console.WriteLine("Uninstall which plugin?");
                c.SelectedItemBackgroundColor = Console.ForegroundColor;
                c.SelectedItemForegroundColor = Console.BackgroundColor;
            });

        foreach (var plugin in plugins)
        {
            var d = plugin;
            menu.Add($"{d.DisplayName}  ({d.DirectoryName})", thisMenu =>
            {
                if (AskYesNoQuestion($"Uninstall '{d.DisplayName}'?"))
                {
                    ServiceHelper.PluginService.Uninstall(d);
                    ServiceHelper.SettingsService.RemovePluginSettings(d.DirectoryName);
                    ServiceHelper.SettingsService.Save();
                    Pause();
                }
                thisMenu.CloseMenu();
            });
        }

        menu.Add("Cancel", ConsoleMenu.Close);
        menu.Show();
    }

    private static void InstallPluginFromGithub()
    {
        Console.WriteLine();
        Console.WriteLine("Enter GitHub repo (owner/repo) or full URL.");
        Console.WriteLine("Example: openfpga-library/pocket-plugin");
        Console.Write("> ");
        var spec = Console.ReadLine();

        if (string.IsNullOrWhiteSpace(spec))
        {
            Console.WriteLine("Cancelled.");
            Pause();
            return;
        }

        if (ServiceHelper.PluginService.InstallFromGithub(spec.Trim()))
            AskForPluginFoldersAfterInstall(spec.Trim(), CLASSIC_FOLDERS_HINT);

        Pause();
    }

    private static void CheckAllPluginsForUpdates()
    {
        Console.WriteLine();
        var plugins = ServiceHelper.PluginService.Discover();
        var managed = plugins.Where(p => !string.IsNullOrEmpty(p.Repo)).ToList();

        if (managed.Count == 0)
        {
            Console.WriteLine("No plugins have a recorded GitHub repo to check.");
            Pause();
            return;
        }

        var updates = new List<(PluginDescriptor plugin, string newTag)>();
        foreach (var plugin in managed)
        {
            Console.WriteLine($"Checking {plugin.DisplayName} ({plugin.Repo})...");
            var newTag = ServiceHelper.PluginService.CheckForUpdate(plugin);
            if (newTag != null)
                updates.Add((plugin, newTag));
        }

        if (updates.Count == 0)
        {
            Console.WriteLine("All plugins up to date.");
            Pause();
            return;
        }

        foreach (var (plugin, newTag) in updates)
        {
            Console.WriteLine();
            Console.WriteLine($"  {plugin.DisplayName}: {plugin.InstalledTag} → {newTag}");
            if (AskYesNoQuestion("Update?"))
                ServiceHelper.PluginService.Update(plugin);
        }

        Pause();
    }
}
