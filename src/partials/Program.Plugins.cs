using Pannella.Helpers;
using Pannella.Models.Plugins;
using Pannella.Models.Settings;
using Pannella.Options;
using Pannella.Services;

namespace Pannella;

internal static partial class Program
{
    private static void RunPlugins(PluginsOptions options)
    {
        var plugins = ServiceHelper.PluginService;

        if (options.List)
        {
            ListPlugins();
        }
        else if (options.Browse)
        {
            BrowsePluginCatalogCli();
        }
        else if (!string.IsNullOrWhiteSpace(options.Install))
        {
            var entry = ServiceHelper.CoresService.GetPluginCatalogEntry(options.Install);
            string slug = entry?.Slug ?? options.Install.Trim();

            if (plugins.InstallFromGithub(slug) && !AssumeYes && !Console.IsInputRedirected)
                AskForPluginFoldersAfterInstall(slug,
                    $"You can change them later with: pupdate plugins --set-path {slug} --folder name=/path");
        }
        else if (!string.IsNullOrWhiteSpace(options.Run))
        {
            var descriptor = RequirePlugin(options.Run);

            if (descriptor != null)
            {
                plugins.Run(descriptor, AssumeYes);
            }
        }
        else if (!string.IsNullOrWhiteSpace(options.Remove))
        {
            var descriptor = RequirePlugin(options.Remove);

            if (descriptor != null)
            {
                plugins.Uninstall(descriptor);
                ServiceHelper.SettingsService.RemovePluginSettings(descriptor.DirectoryName);
                ServiceHelper.SettingsService.Save();
            }
        }
        else if (options.Update)
        {
            UpdatePluginsCli(options.Name);
        }
        else if (!string.IsNullOrWhiteSpace(options.SetAuto))
        {
            var descriptor = RequirePlugin(options.SetAuto);

            if (descriptor == null)
            {
                return;
            }

            if (!Enum.TryParse(options.Phase, ignoreCase: true, out PluginPhase phase))
            {
                Console.WriteLine($"Unknown phase '{options.Phase}'. Use 'before' or 'after'.");
                return;
            }

            ServiceHelper.SettingsService.SetPluginAutoRun(descriptor.DirectoryName, descriptor.Repo, true, phase);
            ServiceHelper.SettingsService.Save();
            Console.WriteLine($"{descriptor.DisplayName} will run {phase} cores during 'Update All'.");
        }
        else if (!string.IsNullOrWhiteSpace(options.UnsetAuto))
        {
            var descriptor = RequirePlugin(options.UnsetAuto);

            if (descriptor == null)
            {
                return;
            }

            ServiceHelper.SettingsService.SetPluginAutoRun(descriptor.DirectoryName, null, false);
            ServiceHelper.SettingsService.Save();
            Console.WriteLine($"{descriptor.DisplayName} will no longer run during 'Update All'.");
        }
        else if (!string.IsNullOrWhiteSpace(options.SetPath))
        {
            SetPluginPathCli(options.SetPath, options.Folder);
        }
        else
        {
            Console.WriteLine("Specify one of: -l, -b, -i <plugin>, -r <plugin>, --remove <plugin>, -u, --set-auto <plugin>, --unset-auto <plugin>, --set-path <plugin>");
        }
    }

    private static void SetPluginPathCli(string pluginSpec, string assignment)
    {
        var descriptor = RequirePlugin(pluginSpec);

        if (descriptor == null)
            return;

        int split = assignment?.IndexOf('=') ?? -1;

        if (split <= 0)
        {
            Console.WriteLine("Use --folder name=folder (or name= to clear it).");
            return;
        }

        string name = assignment[..split].Trim();

        if (!descriptor.Paths.ContainsKey(name))
        {
            Console.WriteLine(descriptor.Paths.Count == 0
                ? $"{descriptor.DisplayName} doesn't declare any paths."
                : $"{descriptor.DisplayName} has no path '{name}'. Its paths: {string.Join(", ", descriptor.Paths.Keys)}");
            return;
        }

        Console.WriteLine(AssignPluginFolder(descriptor, name, assignment[(split + 1)..]));
    }

    private static PluginDescriptor RequirePlugin(string spec)
    {
        var descriptor = FindInstalledPlugin(spec);

        if (descriptor == null)
        {
            Console.WriteLine($"Plugin '{spec}' is not installed. Use -l to list installed plugins.");
        }

        return descriptor;
    }

    // Accepts the same identifiers as --install (catalog id, owner/repo, URL) as well as the plugin's name.
    private static PluginDescriptor FindInstalledPlugin(string spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            return null;
        }

        spec = spec.Trim();
        var plugins = ServiceHelper.PluginService;

        return plugins.FindByName(spec)
               ?? plugins.FindByRepo(spec)
               ?? (ServiceHelper.CoresService.GetPluginCatalogEntry(spec) is { } entry
                   ? plugins.FindByRepo(entry.Slug)
                   : null);
    }

    private static string PluginId(PluginDescriptor plugin)
    {
        return (plugin.Repo == null ? null : ServiceHelper.CoresService.GetPluginCatalogEntry(plugin.Repo)?.id)
               ?? plugin.DirectoryName;
    }

    private static void ListPlugins()
    {
        var plugins = ServiceHelper.PluginService.Discover();

        if (plugins.Count == 0)
        {
            Console.WriteLine($"No plugins installed in: {ServiceHelper.PluginsDirectory}");
            return;
        }

        Console.WriteLine();

        foreach (var plugin in plugins)
        {
            Console.WriteLine(plugin.DisplayName);
            Console.WriteLine($"  {PluginId(plugin)}  {plugin.InstalledTag ?? "(local)"}  auto: {PluginAutoLabel(plugin)}  runtime: v{plugin.RuntimeVersion}");

            if (!plugin.Supported)
            {
                Console.WriteLine("    Needs a newer pupdate to run.");
            }

            if (!string.IsNullOrWhiteSpace(plugin.Description))
            {
                Console.WriteLine(Util.WordWrap(plugin.Description, 80, "    "));
            }

            foreach (string name in plugin.Paths.Keys)
            {
                Console.WriteLine($"    {PluginPathLabel(plugin, name)}");
            }

            Console.WriteLine();
        }
    }

    private static void BrowsePluginCatalogCli()
    {
        var catalog = ServiceHelper.CoresService.PluginCatalogList;

        if (catalog.Count == 0)
        {
            Console.WriteLine("The plugin catalog is empty or could not be loaded.");
            return;
        }

        Console.WriteLine();

        foreach (var entry in catalog)
        {
            bool installed = ServiceHelper.PluginService.FindByRepo(entry.Slug) != null;

            PrintPluginCatalogEntry(entry, installed);
        }
    }

    private static void PrintPluginCatalogEntry(PluginCatalogEntry entry, bool installed)
    {
        Console.WriteLine($"{entry.id}{(installed ? "  [installed]" : string.Empty)}");
        Console.WriteLine($"  {entry.name}{(string.IsNullOrEmpty(entry.author) ? string.Empty : $" by {entry.author}")}");

        if (!string.IsNullOrWhiteSpace(entry.description))
        {
            Console.WriteLine(Util.WordWrap(entry.description, 80, "    "));
        }

        Console.WriteLine($"    More info: {entry.RepoUrl}");

        foreach (var link in entry.links)
        {
            Console.WriteLine($"               {link}");
        }

        Console.WriteLine(entry.requires_input
            ? $"    Asks questions when run (unattended runs skip it); suggested phase: {entry.SuggestedPhase ?? PluginPhase.after} cores"
            : $"    Runs without input; suggested phase: {entry.SuggestedPhase ?? PluginPhase.after} cores");

        Console.WriteLine();
    }

    private static void UpdatePluginsCli(string name)
    {
        var only = string.IsNullOrWhiteSpace(name) ? null : FindInstalledPlugin(name);
        var plugins = ServiceHelper.PluginService.Discover()
            .Where(p => !string.IsNullOrEmpty(p.Repo))
            .Where(p => string.IsNullOrWhiteSpace(name) ||
                        string.Equals(p.DirectoryName, only?.DirectoryName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (plugins.Count == 0)
        {
            Console.WriteLine("No matching plugins with a recorded GitHub repo to update.");
            return;
        }

        int updated = 0;

        foreach (var plugin in plugins)
        {
            Console.WriteLine($"Checking {plugin.DisplayName} ({plugin.Repo})...");
            string newTag = ServiceHelper.PluginService.CheckForUpdate(plugin);

            if (newTag == null)
            {
                continue;
            }

            Console.WriteLine($"  {plugin.InstalledTag} -> {newTag}");
            ServiceHelper.PluginService.Update(plugin);
            updated++;
        }

        Console.WriteLine(updated == 0 ? "All plugins up to date." : $"Updated {updated} plugin(s).");
    }

    // Expands ~ and makes the path absolute. Null when it isn't an existing folder.
    internal static string ResolveFolderInput(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;

        string path = input.Trim().Trim('"');

        if (path == "~" || path.StartsWith("~/") || path.StartsWith("~\\"))
            path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path.Length > 1 ? path[2..] : "");

        try
        {
            path = Path.GetFullPath(path);
        }
        catch
        {
            return null;
        }

        return Directory.Exists(path) ? path : null;
    }

    internal static string PluginPathLabel(PluginDescriptor plugin, string name)
    {
        var spec = plugin.Paths[name];
        string folder = ServiceHelper.SettingsService.GetPluginPath(plugin.DirectoryName, name) ?? "(not set)";
        string kind = (spec.Required ? "required, " : "") + (spec.ReadWrite ? "read/write" : "read-only");

        return $"{name}: {folder}  ({kind})";
    }

    // Saves the folder for a declared path (empty input clears it). Returns a message for the user.
    internal static string AssignPluginFolder(PluginDescriptor plugin, string name, string input)
    {
        var settings = ServiceHelper.SettingsService;

        if (string.IsNullOrWhiteSpace(input))
        {
            if (settings.GetPluginPath(plugin.DirectoryName, name) == null)
                return $"{plugin.DisplayName}: '{name}' not set.";

            settings.SetPluginPath(plugin.DirectoryName, name, null);
            settings.Save();
            return $"{plugin.DisplayName}: cleared the folder for '{name}'.";
        }

        string folder = ResolveFolderInput(input);

        if (folder == null)
            return $"Folder not found: {input.Trim()}";

        settings.SetPluginPath(plugin.DirectoryName, name, folder);
        settings.Save();
        return $"{plugin.DisplayName}: '{name}' set to {folder}.";
    }

    private static string PluginAutoLabel(PluginDescriptor plugin)
    {
        var settings = ServiceHelper.SettingsService.GetPluginSettings(plugin.DirectoryName);

        return settings.run_on_update ? $"{settings.phase} cores" : "off";
    }
}
