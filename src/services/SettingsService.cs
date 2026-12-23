using Newtonsoft.Json;
using Pannella.Helpers;
using Pannella.Models.OpenFPGA_Cores_Inventory.V3;
using Pannella.Models.Settings;

namespace Pannella.Services;

public class SettingsService
{
    private const string OLD_SETTINGS_FILENAME = "pocket_updater_settings.json";
    private const string SETTINGS_FILENAME = "pupdate_settings.json";
    internal static string ROMSETS_ENDPOINT = "https://raw.githubusercontent.com/mattpannella/pupdate/refs/heads/main/romsets.json";

    private readonly Settings settings;
    private readonly string settingsFile;
    private readonly List<Core> missingCores;

    public Config Config => this.settings.config;
    public Debug Debug => this.settings.debug;
    public Credentials Credentials => this.settings.credentials;

    public SettingsService(string settingsPath, List<Core> cores = null)
    {
        this.settings = new Settings();
        this.missingCores = new List<Core>();

        string file = Path.Combine(settingsPath, SETTINGS_FILENAME);
        string oldFile = Path.Combine(settingsPath, OLD_SETTINGS_FILENAME);
        string json = null;

        if (File.Exists(file))
        {
            json = File.ReadAllText(file);
        }
        else if (File.Exists(oldFile))
        {
            json = File.ReadAllText(oldFile);
            File.Delete(oldFile);
        }

        if (!string.IsNullOrEmpty(json))
        {
            settings = JsonConvert.DeserializeObject<Settings>(json);
            settings.config.Migrate();
        }

        // band-aid to fix old settings files
        settings.config ??= new Config();
        settings.plugin_settings ??= new SortedDictionary<string, PluginSettings>(StringComparer.InvariantCultureIgnoreCase);
        this.settingsFile = file;

        if (cores != null)
        {
            this.InitializeCoreSettings(cores);
        }

        this.Save();
    }

    public void Save()
    {
        var options = new JsonSerializerSettings { ContractResolver = ArchiveContractResolver.INSTANCE };
        var json = JsonConvert.SerializeObject(settings, Formatting.Indented, options);

        File.WriteAllText(this.settingsFile, json);
    }

    /// <summary>
    /// loop through every core, and add any missing ones to the settings file
    /// </summary>
    public void InitializeCoreSettings(List<Core> cores)
    {
        settings.core_settings ??= new SortedDictionary<string, CoreSettings>(StringComparer.InvariantCultureIgnoreCase);

        foreach (Core core in cores)
        {
            if (!settings.core_settings.TryGetValue(core.id, out var coreSettings))
            {
                this.missingCores.Add(core);
            }
            else if (coreSettings.requires_license && !core.requires_license)
            {
                this.missingCores.Add(core);
                coreSettings.requires_license = false;
            }
            else if (core.requires_license)
            {
                coreSettings.requires_license = true;
            }
        }
    }

    public void EnableCore(string name, bool? pocketExtras = null, string pocketExtrasVersion = null)
    {
        if (!settings.core_settings.TryGetValue(name, out CoreSettings coreSettings))
        {
            coreSettings = new CoreSettings();

            settings.core_settings.Add(name, coreSettings);
        }

        coreSettings.skip = false;

        if (pocketExtras.HasValue)
            coreSettings.pocket_extras = pocketExtras.Value;

        if (!string.IsNullOrEmpty(pocketExtrasVersion))
            coreSettings.pocket_extras_version = pocketExtrasVersion;
    }

    public void DisableCore(string name)
    {
        if (settings.core_settings.TryGetValue(name, out CoreSettings value))
        {
            value.skip = true;
        }
        else
        {
            CoreSettings core = new CoreSettings { skip = true };

            settings.core_settings.Add(name, core);
        }
    }

    public void PinCoreVersion(string name, string version)
    {
        var coreSettings = GetCoreSettings(name);
        coreSettings.pinned_version = version;
        settings.core_settings[name] = coreSettings;
    }

    public void UnpinCoreVersion(string name)
    {
        var coreSettings = GetCoreSettings(name);
        coreSettings.pinned_version = null;
        settings.core_settings[name] = coreSettings;
    }

    public void DisablePocketExtras(string name)
    {
        if (settings.core_settings.TryGetValue(name, out CoreSettings value))
        {
            value.pocket_extras = false;
            value.pocket_extras_version = null;
        }
    }

    public void DisableDisplayModes(string name)
    {
        if (settings.core_settings.TryGetValue(name, out CoreSettings value))
        {
            value.display_modes = false;
            value.original_display_modes = null;
            value.selected_display_modes = null;
        }
    }

    public List<Core> GetMissingCores() => this.missingCores;

    // False until the user has chosen any cores, i.e. a fresh install.
    public bool HasCoreSelections => settings.core_settings is { Count: > 0 };

    public void ClearMissingCores() => this.missingCores.Clear();

    public void EnableMissingCores()
    {
        foreach (var core in this.missingCores)
        {
            EnableCore(core.id);
        }
    }

    public void DisableMissingCores()
    {
        foreach (var core in this.missingCores)
        {
            DisableCore(core.id);
        }
    }

    // This is used by the RetroDriven Pocket Updater Windows Application
    // ReSharper disable once UnusedMember.Global
    public void UpdateConfig(Config config)
    {
        settings.config = config;
    }

    public CoreSettings GetCoreSettings(string name)
    {
        return settings.core_settings.TryGetValue(name, out CoreSettings value)
            ? value
            : new CoreSettings { skip = IsUndecidedNewCore(name) };
    }

    // A new core the user hasn't chosen yet: treated as unselected, and left alone by the updater.
    public bool IsUndecidedNewCore(string name) =>
        !settings.core_settings.ContainsKey(name) && this.missingCores.Any(c => c.id == name);

    public IReadOnlyDictionary<string, PluginSettings> PluginSettings => settings.plugin_settings;

    public PluginSettings GetPluginSettings(string directoryName)
    {
        return directoryName != null && settings.plugin_settings.TryGetValue(directoryName, out PluginSettings value)
            ? value
            : new PluginSettings();
    }

    // Entries only exist for plugins that auto-run or have assigned folders.
    public void SetPluginAutoRun(string directoryName, string repo, bool enabled, PluginPhase phase = PluginPhase.after)
    {
        settings.plugin_settings.TryGetValue(directoryName, out PluginSettings existing);

        if (!enabled)
        {
            if (existing == null)
                return;

            existing.run_on_update = false;
            existing.phase = PluginPhase.after;
            RemovePluginEntryIfEmpty(directoryName, existing);
            return;
        }

        existing ??= new PluginSettings();
        existing.repo = repo;
        existing.run_on_update = true;
        existing.phase = phase;
        settings.plugin_settings[directoryName] = existing;
    }

    public string GetPluginPath(string directoryName, string name)
    {
        return GetPluginSettings(directoryName).paths?.GetValueOrDefault(name);
    }

    public void SetPluginPath(string directoryName, string name, string folder)
    {
        settings.plugin_settings.TryGetValue(directoryName, out PluginSettings existing);

        if (string.IsNullOrWhiteSpace(folder))
        {
            if (existing?.paths == null)
                return;

            existing.paths.Remove(name);

            if (existing.paths.Count == 0)
                existing.paths = null;

            RemovePluginEntryIfEmpty(directoryName, existing);
            return;
        }

        existing ??= new PluginSettings();
        existing.paths ??= new Dictionary<string, string>();
        existing.paths[name] = folder;
        settings.plugin_settings[directoryName] = existing;
    }

    public void RemovePluginSettings(string directoryName)
    {
        settings.plugin_settings.Remove(directoryName);
    }

    private void RemovePluginEntryIfEmpty(string directoryName, PluginSettings entry)
    {
        if (!entry.run_on_update && entry.paths is not { Count: > 0 })
            settings.plugin_settings.Remove(directoryName);
    }

    public void SyncRomsets()
    {
        string json;
        string filename = "romsets.json";
        
        if (File.Exists(filename))
        {
            try
            {
                json = File.ReadAllText(filename);
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to read local romsets file: {filename}", ex);
            }
        }
        else
        {
            try
            {
                json = HttpHelper.Instance.GetHTML(ROMSETS_ENDPOINT);
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to fetch romsets from {ROMSETS_ENDPOINT}", ex);
            }
        }

        List<Archive> remoteRomsets;
        try
        {
            remoteRomsets = JsonConvert.DeserializeObject<List<Archive>>(json);
            if (remoteRomsets == null)
            {
                throw new Exception("Deserialized romsets list is null");
            }
        }
        catch (Exception ex)
        {
            throw new Exception("Failed to deserialize romsets JSON", ex);
        }

        // Filter to only core_specific_archive types
        remoteRomsets = remoteRomsets
            .Where(r => r.type == ArchiveType.core_specific_archive)
            .ToList();

        foreach (var remoteRomset in remoteRomsets)
        {
            var existingArchive = settings.config.archives
                .FirstOrDefault(a => a.name.Equals(remoteRomset.name, StringComparison.InvariantCultureIgnoreCase));

            if (existingArchive != null)
            {
                existingArchive.name = remoteRomset.name;
                // Update files and file_extensions for existing entry
                existingArchive.files = remoteRomset.files;
                existingArchive.file_extensions = remoteRomset.file_extensions;
            }
            else
            {
                // Add new entry
                settings.config.archives.Add(remoteRomset);
            }
        }

        this.Save();
    }
}
