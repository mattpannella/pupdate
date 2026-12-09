using Pannella.Helpers;
using Pannella.Services;

namespace Pannella;

internal static partial class Program
{
    internal const string USAGE_CONSENT_MESSAGE =
        "pupdate will now share which cores and games you've played recently " +
        "(your Pocket's System/recent.bin) with the openFPGA cores usage stats. " +
        "No account or personal info is sent.\n\n" +
        "You can change this any time in Settings.";

    internal static bool UsageConsentNeeded(object parsed) =>
        parsed is Options.MenuOptions && !AssumeYes && !Console.IsInputRedirected &&
        !ServiceHelper.SettingsService.Config.usage_prompt_completed;

    internal static void ApplyUsageConsent(bool share)
    {
        var config = ServiceHelper.SettingsService.Config;

        config.submit_usage_data = share;
        config.usage_prompt_completed = true;
        ServiceHelper.SettingsService.Save();
    }

    private static void PromptForUsageConsentInConsole()
    {
        Console.WriteLine();
        Console.WriteLine(USAGE_CONSENT_MESSAGE);
        Console.Write("Share usage data? [Y]es / [N]o (default Y): ");

        ConsoleKey key = Console.ReadKey(intercept: false).Key;

        Console.WriteLine();

        ApplyUsageConsent(key != ConsoleKey.N);
    }

    internal static void SubmitUsageReport() =>
        UsageReportService.SubmitInBackground(ServiceHelper.SettingsService.Config, ServiceHelper.UpdateDirectory);
}
