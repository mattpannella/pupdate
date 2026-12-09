using Pannella.Helpers;
using Pannella.Models.Settings;
using Pannella.TUI;

namespace Pannella.Services;

internal static class UsageReportService
{
    internal static string USAGE_END_POINT = "https://openfpga-cores.mattpannella.workers.dev/usage";

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

    public static bool ShouldSubmit(Config config) =>
        config.usage_prompt_completed && config.submit_usage_data;

    public static string GetRecentFilePath(string updateDirectory) =>
        Path.Combine(updateDirectory, "System", "recent.bin");

    public static string BuildUrl(DateTime modifiedUtc)
    {
        string playedAt = modifiedUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");

        return $"{USAGE_END_POINT}?played_at={Uri.EscapeDataString(playedAt)}";
    }

    public static Task SubmitInBackground(Config config, string updateDirectory)
    {
        if (config == null || updateDirectory == null || !ShouldSubmit(config))
        {
            return Task.CompletedTask;
        }

        string path = GetRecentFilePath(updateDirectory);

        if (!File.Exists(path))
        {
            SessionLog.Record("Usage report skipped: System/recent.bin not found");
            return Task.CompletedTask;
        }

        return Task.Run(() =>
        {
            try
            {
                byte[] body = File.ReadAllBytes(path);
                string url = BuildUrl(File.GetLastWriteTimeUtc(path));
                var status = HttpHelper.Instance.PostBytes(url, body, "application/octet-stream", TIMEOUT);

                SessionLog.Record($"Usage report: {(int)status}");
            }
            catch (Exception ex)
            {
                SessionLog.Record($"Usage report failed: {ex.Message}");
            }
        });
    }
}
