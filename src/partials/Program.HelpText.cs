namespace Pannella;

internal static partial class Program
{
    private const string HELP_TEXT =
"""
Usage:

  menu                     Interactive Main Menu (Default Verb)
    -p, --path                Absolute path to install location
    -s, --skip-update         Go straight to the menu, without looking for an update
    -t, --tui                 Use the full-screen UI (the default)
        --classic             Use the classic menu

  fund                     List sponsor links. Lists all if no core is provided
    -p, --path                Absolute path to install location
    -c, --core                The core to check funding links for
    
  update                   Run update all. (Can be configured via the settings menu)
    -p, --path                Absolute path to install location
    -c, --core                The core you want to update. Runs for all otherwise
    -r, --clean               Clean install. Remove all existing core files, and force a fresh re-install
    -u, --updated-assets-only Only check/download assets for cores that are updated during this run
    -y, --yes                 Non-interactive: assume defaults for all prompts (for CI/cron). Exits non-zero on failure
  
  uninstall                Delete a core
    -p, --path                Absolute path to install location
    -c, --core                The core you want to uninstall. Required
    -a, --assets              Delete the core specific Assets folder. ex: Assets/{platform}/{corename}

  rate                     Rate a core, or show its rating
    -p, --path                Absolute path to install location
    -c, --core                The core to rate. Required
    -s, --stars               Your rating, 1 to 5. Laeave blank to show the core's rating
        --withdraw            Withdraw your rating

  assets                   Run the asset downloader
    -p, --path                Absolute path to install location
    -c, --core                The core you want to download assets for.

  firmware                 Check for Pocket firmware updates
    -p, --path                Absolute path to install location

  images                   Download image packs
    -p, --path                Absolute path to install location
    -o, --owner               Image pack repo username
    -i, --imagepack           Github repo name for image pack
    -v, --variant             The optional variant

  instance-generator       Run the instance JSON generator for PC Engine CD
    -p, --path                Absolute path to install location

  backup-saves             Compress and backup Saves & Memories directories
    -p, --path                Absolute path to install location
    -l, --location            Absolute path to backup location. Required
    -s, --save                Save settings to the config file for use during 'Update All'

  gameboy-palettes         Download and install Game Boy color palettes
    -p, --path                Absolute path to install location

  pocket-library-images    Download and install Pocket library images
    -p, --path                Absolute path to install location
    -n, --name                Catalog entry id from pocket_library_images.json (omit for Spiritualized archive)
    -i, --info                Show details for the specified name
    -l, --list                List catalog entries (Spiritualized = run with no -n)

  pocket-extras            Download Pocket Extras
    -p, --path                Absolute path to install location
    -n, --name                The extra to install or query (required unless -l)
    -i, --info                Show details for the specified name
    -l, --list                List all extras and their details

  display-modes            Apply recommended (curated) display modes from display_modes.json
    -p, --path                Absolute path to install location

  prune-memories           Prune old save states (memories) for installed cores
    -p, --path                Absolute path to install location
    -c, --core                Limit pruning to this core (optional)

  clear-archive-cache      Delete cached archive downloads (requires cache archive files enabled in settings)
    -p, --path                Absolute path to install location
    -y, --yes                 Confirm clearing (required)

  validate-cores           Check installed cores for missing or invalid JSON files
    -p, --path                Absolute path to install location
    -f, --fix                 Reinstall (clean) any cores with missing or invalid JSON

  platforms                Archive or unarchive Pocket platform files
    -p, --path                Absolute path to install location
    -l, --list                List platforms and their archive status
    -a, --archive             Comma-separated platform ids to archive
    -u, --unarchive           Comma-separated platform ids to unarchive
        --archive-unused      Archive all platforms with no installed core

  plugins                  List, install, run, update or remove plugins
    -p, --path                Absolute path to install location
    -l, --list                List installed plugins
    -b, --browse              List the plugins in the catalog
    -i, --install             Install a plugin: owner/repo, a github.com URL, or a catalog id
    -r, --run                 Run a plugin
    -y, --yes                 With --run: answer any prompt with Kill (unattended)
        --remove              Uninstall a plugin
    -u, --update              Update installed plugins (all, or just -n)
    -n, --name                Limit --update to this plugin
        --set-auto            Run this plugin during 'Update All'
        --phase               before or after cores, for --set-auto (default: after)
        --unset-auto          Stop running this plugin during 'Update All'
        --set-path            Set a folder for one of this plugin's paths (with --folder)
        --folder              name=folder for --set-path (name= clears it)
    A plugin can be given as its catalog id (e.g. coinop-license), owner/repo, or its name.

  update-self              Check for updates to pupdate

  help                     Display more information on a specific command.

  version                  Display version information.
""";
}
