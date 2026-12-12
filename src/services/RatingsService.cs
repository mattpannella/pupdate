using System.Net;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Pannella.Helpers;
using Pannella.Models.OpenFPGA_Cores_Inventory.V3;
using Pannella.Models.Ratings;
using Pannella.TUI;

namespace Pannella.Services;

internal static class RatingsService
{
    internal const string RATING = "rating";
    internal const string UNAVAILABLE = "Ratings are unavailable right now.";

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);
    private static readonly object SYNC = new();

    private static Task loadTask;
    private static List<RatingQuestion> questions = new();
    private static Dictionary<string, CoreScore> scores = new();
    private static Dictionary<string, string> mine = new();   //"<core_id>|<question>" -> choice key

    public static bool Loaded { get; private set; }

    public static bool Loading
    {
        get
        {
            lock (SYNC)
            {
                return loadTask is { IsCompleted: false };
            }
        }
    }

    public static event Action Updated;

    private static string QuestionsUrl => $"{ApiEndpoints.BASE}/ratings/questions";
    private static string ScoresUrl => $"{ApiEndpoints.BASE}/ratings/scores";
    private static string MineUrl => $"{ApiEndpoints.BASE}/ratings/mine";
    private static string RateUrl => $"{ApiEndpoints.BASE}/ratings";

    public static Task LoadInBackground()
    {
        lock (SYNC)
        {
            return loadTask ??= Task.Run(Load);
        }
    }

    public static bool EnsureLoaded()
    {
        try
        {
            LoadInBackground().Wait();
        }
        catch
        {
            //nah
        }

        return Loaded;
    }

    private static void Load()
    {
        var q = Task.Run(() => Fetch(QuestionsUrl, ParseQuestions));
        var s = Task.Run(() => Fetch(ScoresUrl, ParseScores));
        var m = Task.Run(() => Fetch(MineUrl, ParseMine));

        Task.WaitAll(q, s, m);

        lock (SYNC)
        {
            questions = q.Result ?? new List<RatingQuestion>();
            scores = s.Result ?? new Dictionary<string, CoreScore>();
            mine = m.Result ?? new Dictionary<string, string>();
            Loaded = q.Result != null && s.Result != null;
        }

        SessionLog.Record(Loaded ? "Ratings loaded" : "Ratings unavailable");
        RaiseUpdated();
    }

    private static T Fetch<T>(string url, Func<string, T> parse) where T : class
    {
        try
        {
            var (status, body) = HttpHelper.Instance.GetApp(url, TIMEOUT);

            if (status != HttpStatusCode.OK)
            {
                SessionLog.Record($"Ratings: {url} returned {(int)status}");
                return null;
            }

            return parse(body);
        }
        catch (Exception ex)
        {
            SessionLog.Record($"Ratings: {url} failed: {ex.Message}");
            return null;
        }
    }

    internal static List<RatingQuestion> ParseQuestions(string json) =>
        JsonConvert.DeserializeObject<DataEnvelope<List<RatingQuestion>>>(json)?.data?
            .Where(question => question?.key != null)
            .Select(question =>
            {
                question.choices = question.choices?.Where(choice => choice?.key != null).ToList()
                    ?? new List<RatingChoice>();
                return question;
            })
            .ToList();

    internal static Dictionary<string, CoreScore> ParseScores(string json) =>
        JsonConvert.DeserializeObject<DataEnvelope<Dictionary<string, CoreScore>>>(json)?.data;

    internal static Dictionary<string, string> ParseMine(string json) =>
        JsonConvert.DeserializeObject<DataEnvelope<Dictionary<string, string>>>(json)?.data;

    public static IReadOnlyList<RatingQuestion> Questions
    {
        get
        {
            lock (SYNC)
            {
                return questions.ToList();
            }
        }
    }

    public static RatingQuestion RatingQuestion => Questions.FirstOrDefault(question => question.key == RATING);
    public static IReadOnlyDictionary<string, int> GetTally(string coreId, string question)
    {
        lock (SYNC)
        {
            if (coreId != null && scores.TryGetValue(coreId, out var score) &&
                score?.questions != null && score.questions.TryGetValue(question, out var tally) && tally != null)
            {
                return tally.Where(pair => pair.Key != "total").ToDictionary(pair => pair.Key, pair => pair.Value);
            }

            return new Dictionary<string, int>();
        }
    }

    public static string GetMine(string coreId, string question)
    {
        lock (SYNC)
        {
            return mine.TryGetValue($"{coreId}|{question}", out var choice) ? choice : null;
        }
    }

    public static bool TryGetAverage(string coreId, RatingQuestion question, out double average, out int count)
    {
        average = 0;
        count = 0;

        if (question == null)
        {
            return false;
        }

        double sum = 0;

        foreach (var (choiceKey, n) in GetTally(coreId, question.key))
        {
            double? value = question.choices.FirstOrDefault(choice => choice.key == choiceKey)?.score;

            if (value == null || n <= 0)
            {
                continue;
            }

            sum += value.Value * n;
            count += n;
        }

        if (count == 0)
        {
            return false;
        }

        average = Math.Round(sum / count, 1);

        return true;
    }

    public static bool TryGetRating(string coreId, out double average, out int count) =>
        TryGetAverage(coreId, RatingQuestion, out average, out count);

    // only cores in the inventory can be rated
    public static bool CanRate(Core core) => core?.repository != null;

    // choice "" withdraws.
    public static RateResult Rate(string coreId, string question, string choice)
    {
        RateResult result;

        try
        {
            string json = JsonConvert.SerializeObject(new { core_id = coreId, question, choice = choice ?? string.Empty });
            var (status, body) = HttpHelper.Instance.PostJson(RateUrl, json, TIMEOUT);

            result = MapResponse(status, body, string.IsNullOrEmpty(choice));
        }
        catch (Exception ex)
        {
            SessionLog.Record($"Rating failed: {ex.Message}");
            result = new RateResult(RateOutcome.Unavailable, UNAVAILABLE);
        }

        if (result.Ok)
        {
            ApplyLocally(coreId, question, choice ?? string.Empty);
            RaiseUpdated();
        }

        return result;
    }

    internal static RateResult MapResponse(HttpStatusCode status, string body, bool withdrew)
    {
        string error = null;

        try
        {
            error = JObject.Parse(body ?? string.Empty)["error"]?.ToString();
        }
        catch
        {
            // not json
        }

        return status switch
        {
            HttpStatusCode.OK => new RateResult(RateOutcome.Ok, withdrew ? "Rating withdrawn." : "Rating saved."),
            HttpStatusCode.BadRequest when error == "unknown core" =>
                new RateResult(RateOutcome.UnknownCore, "This core isn't in the online inventory."),
            HttpStatusCode.TooManyRequests =>
                new RateResult(RateOutcome.RateLimited, "Rating limit reached (45 changes an hour). Try again later."),
            HttpStatusCode.ServiceUnavailable => new RateResult(RateOutcome.Unavailable, UNAVAILABLE),
            _ => new RateResult(RateOutcome.Failed,
                $"Rating failed ({(int)status}{(string.IsNullOrEmpty(error) ? string.Empty : $": {error}")}).")
        };
    }

    internal static void ApplyLocally(string coreId, string question, string choice)
    {
        lock (SYNC)
        {
            string key = $"{coreId}|{question}";
            bool hadAny = mine.Keys.Any(k => k.StartsWith(coreId + "|", StringComparison.Ordinal));

            mine.TryGetValue(key, out string previous);

            if (!scores.TryGetValue(coreId, out var score) || score == null)
            {
                score = new CoreScore();
                scores[coreId] = score;
            }

            score.questions ??= new Dictionary<string, Dictionary<string, int>>();

            if (!score.questions.TryGetValue(question, out var tally) || tally == null)
            {
                tally = new Dictionary<string, int>();
                score.questions[question] = tally;
            }

            if (!string.IsNullOrEmpty(previous) && tally.TryGetValue(previous, out int old))
            {
                tally[previous] = Math.Max(0, old - 1);
            }

            if (string.IsNullOrEmpty(choice))
            {
                mine.Remove(key);
            }
            else
            {
                mine[key] = choice;
                tally[choice] = tally.GetValueOrDefault(choice) + 1;
            }

            bool hasAny = mine.Keys.Any(k => k.StartsWith(coreId + "|", StringComparison.Ordinal));

            if (hasAny && !hadAny)
            {
                score.n++;
            }
            else if (!hasAny && hadAny)
            {
                score.n = Math.Max(0, score.n - 1);
            }
        }
    }

    private static void RaiseUpdated()
    {
        try
        {
            Updated?.Invoke();
        }
        catch (Exception ex)
        {
            SessionLog.Record($"Ratings update handler failed: {ex.Message}");
        }
    }

    internal static void Reset(List<RatingQuestion> q = null, Dictionary<string, CoreScore> s = null,
        Dictionary<string, string> m = null)
    {
        lock (SYNC)
        {
            loadTask = q == null && s == null ? null : Task.CompletedTask;
            questions = q ?? new List<RatingQuestion>();
            scores = s ?? new Dictionary<string, CoreScore>();
            mine = m ?? new Dictionary<string, string>();
            Loaded = q != null && s != null;
        }
    }
}
