using System;
using System.Collections.Generic;
using System.Text;
using Pannella.Helpers;
using Pannella.Models.Events;
using Pannella.Services;
using Terminal.Gui.Drawing;

namespace Pannella.TUI;

/// <summary>
/// Entry point and status/progress hub for the full-screen TUI.
///
/// The status and complete sinks are registered with <see cref="ServiceHelper.Initialize"/>
/// (and on the <see cref="CoreUpdaterService"/>) BEFORE the TUI is built, so messages that
/// fire during pre-flight (initialization, missing-core checks) are captured in a buffer and
/// drained into the status pane once it exists. Every UI mutation is marshaled onto the main
/// loop with <see cref="TuiHost.Invoke"/> because long operations run on background tasks.
/// </summary>
public static class TuiApp
{
    private static readonly object SYNC = new();
    private static readonly List<string> preInitBuffer = new();
    private static StatusPane statusPane;
    private static bool running;

    // When set, status messages are routed here instead of the main pane (e.g. a plugin-run modal
    // captures the plugin's output for the duration of the run so it doesn't clog the pane).
    private static Action<string> statusRedirect;

    /// <summary>
    /// Temporarily route status messages somewhere other than the main pane (pass null to restore).
    /// The target is responsible for marshaling onto the UI thread.
    /// </summary>
    public static void SetStatusRedirect(Action<string> redirect)
    {
        lock (SYNC)
        {
            statusRedirect = redirect;
        }
    }

    /// <summary>Status sink wired into ServiceHelper.Initialize so it survives ReloadSettings.</summary>
    public static void StatusSink(object sender, StatusUpdatedEventArgs e) => PostStatus(e.Message);

    /// <summary>Update-process-complete sink; renders the summary into the log pane.</summary>
    public static void CompleteSink(object sender, UpdateProcessCompleteEventArgs e)
    {
        foreach (string line in SummaryLines(e))
        {
            PostStatus(line);
        }
    }

    public static void PostStatus(string message)
    {
        if (message == null)
        {
            return;
        }

        SessionLog.Record(message);

        Action<string> redirect;

        lock (SYNC)
        {
            redirect = statusRedirect;

            if (redirect == null && (statusPane == null || !running))
            {
                preInitBuffer.Add(message);
                return;
            }
        }

        if (redirect != null)
        {
            redirect(message);
            return;
        }

        TuiHost.Invoke(() => statusPane.AppendLine(message));
    }

    public static void PostProgress(double fraction, double bytesPerSecond)
    {
        StatusPane pane;

        lock (SYNC)
        {
            if (statusPane == null || !running)
            {
                return;
            }

            pane = statusPane;
        }

        TuiHost.Invoke(() => pane.SetProgress(fraction, bytesPerSecond));
    }

    public static void Run(CoreUpdaterService coreUpdaterService, bool checkPluginUpdates = true, bool askUsageConsent = false)
    {
        // ConfigurationManager must be enabled before the application instance is created so the
        // library themes are loaded when the driver initializes.
        TuiTheme.EnsureEnabled();
        TuiHost.Init();

        // Apply the saved color theme before the glyph overrides below, so our checkbox glyphs win
        // regardless of the theme's own glyph config.
        TuiTheme.Apply(ServiceHelper.SettingsService.Config.tui_theme);

        Glyphs.CheckStateChecked = new Rune('■');
        Glyphs.CheckStateUnChecked = new Rune('□');
        Glyphs.Selected = new Rune('■');
        Glyphs.UnSelected = new Rune('□');

        // Route plugin prompts to TUI modals (the classic menu leaves these at their Console
        // defaults). Plugin output is captured per-run by PluginRunModal, which overrides
        // OutputHandler while a plugin runs; this is the fallback when none is active.
        PluginService.OutputHandler = message => PostStatus(message?.TrimEnd());
        PluginService.ChoiceHandler = TuiPluginPrompts.Choice;
        PluginService.TextHandler = TuiPluginPrompts.Text;

        CoreUpdaterService.InstallPluginPrompt = (coreId, repo) => TuiPrompts.FromBackground(() =>
            TuiPrompts.Confirm(TuiHost.App, "Recommended Plugin",
                $"Core {coreId} recommends the plugin {repo}. Install it?"));

        EventHandler<DownloadProgressEventArgs> progressHandler = (_, e) => PostProgress(e.Progress, e.BytesPerSecond);
        HttpHelper.Instance.DownloadProgressUpdate += progressHandler;

        try
        {
            var context = new TuiContext(coreUpdaterService);
            var shell = new TuiShell(context);

            lock (SYNC)
            {
                statusPane = shell.StatusPane;
                running = true;

                // Drain anything buffered during pre-flight straight into the pane
                // (we are on the main thread, before the loop starts).
                foreach (string message in preInitBuffer)
                {
                    statusPane.AppendLine(message);
                }

                preInitBuffer.Clear();
            }

            // Startup sequence, in order once the main loop starts (a modal can't run before the loop
            // exists): the support message, the fresh-install or new-cores choice, then the background
            // plugin work. Chained in one callback so the dialogs never stack on each other.
            bool migrations = ServiceHelper.SettingsService.Config.pending_plugin_migrations is { Count: > 0 };
            bool pluginUpdates = checkPluginUpdates && Program.PluginUpdateCheckDue();
            bool suggestions = Program.HasUnsentPluginSuggestions();

            TuiHost.Invoke(() =>
            {
                SupportModal.Show();

                if (askUsageConsent)
                {
                    bool share = Terminal.Gui.Views.MessageBox.Query(TuiHost.App, "Usage Stats",
                        Program.USAGE_CONSENT_MESSAGE, "_Share", "_Don't share") != 1;

                    Program.ApplyUsageConsent(share);
                    Program.SubmitUsageReport();
                }

                FirstRunDialog.ShowIfNeeded();
                NewCoresDialog.ShowIfNeeded();

                // Only started when there's something to do: a background job expands the status pane.
                if (!migrations && !pluginUpdates && !suggestions)
                {
                    return;
                }

                context.RunBackground(null, () =>
                {
                    if (migrations)
                    {
                        Program.OfferPluginMigrations(
                            message => TuiPrompts.FromBackground(() => TuiPrompts.Confirm(TuiHost.App, "Now a Plugin", message)),
                            message => TuiPrompts.FromBackground(() => Terminal.Gui.Views.MessageBox.Query(TuiHost.App, "Now a Plugin", message, "OK")),
                            PostStatus);
                    }

                    if (suggestions)
                    {
                        Program.OfferPluginSuggestions(
                            message => TuiPrompts.FromBackground(() => TuiPrompts.Confirm(TuiHost.App, "Suggested Plugin", message)),
                            slug => TuiPrompts.FromBackground(() =>
                            {
                                PluginsTab.OfferFolders(slug);
                                return true;
                            }),
                            PostStatus);
                    }

                    if (pluginUpdates)
                    {
                        Program.CheckPluginUpdatesOnLaunch(
                            message => TuiPrompts.FromBackground(() => TuiPrompts.Confirm(TuiHost.App, "Plugin Updates", message)),
                            PostStatus);
                    }
                });
            });

            TuiHost.Run(shell);
        }
        finally
        {
            lock (SYNC)
            {
                running = false;
                statusPane = null;
            }

            HttpHelper.Instance.DownloadProgressUpdate -= progressHandler;

            // Always restore the terminal, even if the run threw. The console mode goes back
            // last: Terminal.Gui's own restore sequences need VT processing still enabled.
            TuiHost.Shutdown();
            WindowsVirtualTerminal.Restore();
        }
    }

    private static IEnumerable<string> SummaryLines(UpdateProcessCompleteEventArgs e)
    {
        yield return new string('-', 40);

        if (!string.IsNullOrEmpty(e.Message))
        {
            yield return e.Message;
        }

        if (e.InstalledCores is { Count: > 0 })
        {
            yield return "Cores Updated:";

            foreach (Dictionary<string, string> core in e.InstalledCores)
            {
                yield return $"  {core["core"]} {core["version"]}";
            }
        }

        if (e.InstalledAssets is { Count: > 0 })
        {
            yield return $"Assets Installed: {e.InstalledAssets.Count}";
        }

        if (e.SkippedAssets is { Count: > 0 })
        {
            yield return $"Assets Not Found: {e.SkippedAssets.Count}";
        }

        if (!string.IsNullOrEmpty(e.FirmwareUpdated))
        {
            yield return $"New firmware downloaded ({e.FirmwareUpdated}). Restart your Pocket to install.";
        }

        if (e.MissingLicenses is { Count: > 0 })
        {
            yield return "Missing or incorrect License file for:";

            foreach (string core in e.MissingLicenses)
            {
                yield return $"  {core}";
            }
        }

        if (e.PluginsRun is { Count: > 0 })
        {
            yield return "Plugins run:";

            foreach (string plugin in e.PluginsRun)
            {
                yield return $"  {plugin}";
            }
        }

        if (e.PluginsNeedInput is { Count: > 0 })
        {
            yield return "Plugins skipped (need input - run them from the Plugins tab):";

            foreach (string plugin in e.PluginsNeedInput)
            {
                yield return $"  {plugin}";
            }
        }

        if (e.PluginsFailed is { Count: > 0 })
        {
            yield return "Plugins failed:";

            foreach (string plugin in e.PluginsFailed)
            {
                yield return $"  {plugin}";
            }
        }

        if (e.RecommendedPlugins is { Count: > 0 })
        {
            yield return "Recommended plugins not installed:";

            foreach (string plugin in e.RecommendedPlugins)
            {
                yield return $"  {plugin}";
            }
        }

        if (e.ErrorCount > 0)
        {
            yield return $"{e.ErrorCount} core(s) failed to update. See the log above for details.";
        }
    }
}
