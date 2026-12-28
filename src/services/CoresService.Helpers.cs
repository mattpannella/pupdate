using Pannella.Helpers;
using Pannella.Models.DisplayModes;
using Pannella.Models.Extras;
using Pannella.Models.OpenFPGA_Cores_Inventory.V3;
using DataSlot = Pannella.Models.Analogue.Shared.DataSlot;
using ArchiveFile = Pannella.Models.Archive.File;
using AnalogueDisplayMode = Pannella.Models.Analogue.Video.DisplayMode;
using File = System.IO.File;

namespace Pannella.Services;

public partial class CoresService
{
    private IEnumerable<Core> GetLocalCores()
    {
        string coresDirectory = Path.Combine(this.installPath, "Cores");

        // Create if it doesn't exist. -- Should we do this?
        // Stops error from being thrown if we do.
        Directory.CreateDirectory(coresDirectory);

        string[] directories = Directory.GetDirectories(coresDirectory, "*", SearchOption.TopDirectoryOnly);
        List<Core> all = new List<Core>();

        foreach (string name in directories)
        {
            string n = Path.GetFileName(name);
            var matches = Cores.Where(i => i.id == n);

            if (!matches.Any())
            {
                Core c = new Core { id = n };
                c.platform = this.ReadPlatformJson(c.id);
                all.Add(c);
            }
        }

        return all;
    }

    public void RefreshLocalCores()
    {
        _ = this.Cores;
        CORES.AddRange(this.GetLocalCores());
    }

    public IEnumerable<string> GetInstalledCoreIds()
    {
        string coresDirectory = Path.Combine(this.installPath, "Cores");

        if (!Directory.Exists(coresDirectory))
            yield break;

        foreach (string directory in Directory.GetDirectories(coresDirectory, "*", SearchOption.TopDirectoryOnly))
        {
            string id = Path.GetFileName(directory);

            if (this.IsInstalled(id))
                yield return id;
        }
    }

    private bool InstallGithubAsset(string identifier, string platformId, string downloadUrl)
    {
        if (downloadUrl == null)
        {
            WriteMessage("No release URL found...");

            return false;
        }

        WriteMessage($"Downloading file {downloadUrl}...");

        string zipPath = Path.Combine(ServiceHelper.TempDirectory, ZIP_FILE_NAME);

        HttpHelper.Instance.DownloadFile(downloadUrl, zipPath);

        WriteMessage("Extracting...");

        string tempDir = Path.Combine(ServiceHelper.TempDirectory, "temp", identifier);

        ZipHelper.ExtractToDirectory(zipPath, tempDir, true);

        // Clean problematic directories and files.
        Util.CleanDir(tempDir, this.installPath, this.settingsService.Config.preserve_platforms_folder, platformId);

        // The incoming zip can re-create an archived platform's JSON in the top-level
        // Platforms folder (un-archiving it). Snapshot what's archived before the copy so
        // we can move any re-created files back into Platforms/_archive afterward.
        List<string> archivedBefore = this.GetArchivedPlatformIds();

        // Move the files into place and delete our core's temp directory.
        WriteMessage("Installing...");
        Util.CopyDirectory(tempDir, this.installPath, true, true);
        Directory.Delete(tempDir, true);

        this.ReArchivePlatforms(archivedBefore);

        // See if the temp directory itself can be removed.
        // Probably not needed if we aren't going to multi-thread this, but this is an async function so let's future proof.
        if (!Directory.GetFiles(Path.Combine(ServiceHelper.TempDirectory, "temp")).Any())
        {
            Directory.Delete(Path.Combine(ServiceHelper.TempDirectory, "temp"));
        }

        File.Delete(zipPath);

        return true;
    }

    private void CheckForPocketExtras(string identifier)
    {
        var coreSettings = this.settingsService.GetCoreSettings(identifier);

        if (coreSettings.pocket_extras)
        {
            PocketExtra pocketExtra = this.GetPocketExtra(identifier);

            if (pocketExtra != null)
            {
                WriteMessage("Reapplying Pocket Extras...");
                this.GetPocketExtra(pocketExtra, this.installPath, false);
            }
        }
    }

    private void CheckForDisplayModes(string identifier)
    {
        var coreSettings = this.settingsService.GetCoreSettings(identifier);

        if (coreSettings.display_modes)
        {
            string[] selectedDisplayModes = coreSettings.selected_display_modes.Split(',');
            List<DisplayMode> displayModes = this.ConvertDisplayModes(selectedDisplayModes);

            WriteMessage("Reapplying Display Modes...");
            this.AddDisplayModes(identifier, displayModes, forceOriginal: true);
        }
    }

    public List<DisplayMode> ConvertDisplayModes(IEnumerable<string> displayModes)
    {
        List<DisplayMode> convertedDisplayModes =
            (from analogueDisplayMode in displayModes
             from displayMode in this.AllDisplayModes
             where analogueDisplayMode == displayMode.value
             select displayMode).ToList();

        return convertedDisplayModes;
    }

    private List<DisplayMode> ConvertDisplayModes(List<AnalogueDisplayMode> analogueDisplayModes)
    {
        List<DisplayMode> convertedDisplayModes =
            (from analogueDisplayMode in analogueDisplayModes
             from displayMode in this.AllDisplayModes
             where analogueDisplayMode.id == displayMode.value
             select displayMode).ToList();

        return convertedDisplayModes;
    }

    internal static string NormalizeDataPath(string dataPath)
    {
        string[] parts = (dataPath ?? string.Empty).Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Any(part => part == ".." || part.Contains(':')))
            return string.Empty;

        return string.Join('/', parts.Where(part => part != "."));
    }

    private bool CheckCrc(string filePath, ArchiveFile archiveFile)
    {
        if (!this.settingsService.Config.crc_check)
        {
            return true;
        }

        if (archiveFile == null)
        {
            return true; // no checksum to compare to
        }

        if (Util.CompareChecksum(filePath, archiveFile.crc32))
        {
            return true;
        }

        WriteMessage($"{Path.GetFileName(filePath)}: Bad checksum!");
        return false;
    }

    private bool CheckLicenseMd5(DataSlot slot, string relativeName, string licenseSlotId, string platform)
    {
        if (slot.md5 != null && licenseSlotId != null && slot.id == licenseSlotId)
        {
            string path = Path.Combine(this.installPath, "Assets", platform);
            string filePath = Path.Combine(path, "common", relativeName);
            bool exists;
            bool checksum = false;

            if (!(exists = File.Exists(filePath)))
            {
                WriteMessage($"License not found at '{filePath}'");
            }
            else if (!(checksum = Util.CompareChecksum(filePath, slot.md5, Util.HashTypes.MD5)))
            {
                WriteMessage("License checksum validation failed.");
                WriteMessage($"Location: '{filePath}'");
            }

            return exists && checksum;
        }

        return true;
    }

    public string GetDownloadUrlForVersion(Core core, string version)
    {
        if (core.repository == null || string.IsNullOrEmpty(version))
            return null;

        if (core.releases != null && core.releases.Count > 0)
        {
            foreach (Release r in core.releases)
            {
                string releaseVersion = r.core?.metadata?.version;
                if (!string.IsNullOrEmpty(releaseVersion) && Util.VersionsMatch(version, releaseVersion))
                    return r.download_url;
            }
        }

        return null;
    }

    public bool CheckLicenseFile(Core core)
    {
        return core.updaters?.license.filename != null &&
               File.Exists(Path.Combine(this.installPath, LICENSE_EXTRACT_LOCATION, core.updaters.license.filename));
    }
}
