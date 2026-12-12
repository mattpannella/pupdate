using System.Net;
using Newtonsoft.Json;
using Pannella.Helpers;
using Pannella.Models.Ratings;
using Pannella.TUI;

namespace Pannella.Services;
internal static class UsageStatsService
{
    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);
    private static readonly object SYNC = new();

    private static Task loadTask;
    private static Dictionary<string, CoreUsage> cores = new();

    public static bool Loaded { get; private set; }

    public static event Action Updated;

    public static Task LoadInBackground()
    {
        lock (SYNC)
        {
            return loadTask ??= Task.Run(Load);
        }
    }

    private static void Load()
    {
        Dictionary<string, CoreUsage> data = null;

        try
        {
            var (status, body) = HttpHelper.Instance.GetApp($"{ApiEndpoints.BASE}/usage/cores", TIMEOUT);

            if (status == HttpStatusCode.OK)
            {
                data = Parse(body);
            }
            else
            {
                SessionLog.Record($"Usage stats returned {(int)status}");
            }
        }
        catch (Exception ex)
        {
            SessionLog.Record($"Usage stats failed: {ex.Message}");
        }

        lock (SYNC)
        {
            cores = data ?? new Dictionary<string, CoreUsage>();
            Loaded = data != null;
        }

        try
        {
            Updated?.Invoke();
        }
        catch (Exception ex)
        {
            SessionLog.Record($"Usage stats update handler failed: {ex.Message}");
        }
    }

    internal static Dictionary<string, CoreUsage> Parse(string json) =>
        JsonConvert.DeserializeObject<DataEnvelope<Dictionary<string, CoreUsage>>>(json)?.data?
            .Where(pair => pair.Value != null)
            .ToDictionary(pair => pair.Key, pair => pair.Value);

    public static CoreUsage Get(string coreId)
    {
        lock (SYNC)
        {
            return coreId != null && cores.TryGetValue(coreId, out var usage) ? usage : null;
        }
    }

    public static int Players(string coreId) => Get(coreId)?.players ?? 0;

    public static List<(string CoreId, CoreUsage Usage)> ForPlatform(string platformId)
    {
        lock (SYNC)
        {
            return cores
                .Where(pair => !string.IsNullOrEmpty(platformId) && pair.Value.platform_id == platformId)
                .OrderByDescending(pair => pair.Value.players)
                .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => (pair.Key, pair.Value))
                .ToList();
        }
    }

    internal static void Reset(Dictionary<string, CoreUsage> data = null)
    {
        lock (SYNC)
        {
            loadTask = data == null ? null : Task.CompletedTask;
            cores = data ?? new Dictionary<string, CoreUsage>();
            Loaded = data != null;
        }
    }
}
