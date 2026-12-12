// ReSharper disable InconsistentNaming

namespace Pannella.Models.Ratings;

public class RatingChoice
{
    public string key { get; set; }
    public string label { get; set; }
    public double? score { get; set; }
}

public class RatingQuestion
{
    public string key { get; set; }
    public string label { get; set; }
    public string prompt { get; set; }
    public double weight { get; set; }
    public List<RatingChoice> choices { get; set; } = new();
}

public class CoreScore
{
    public int n { get; set; }
    public double? score { get; set; }

    public Dictionary<string, Dictionary<string, int>> questions { get; set; } = new();
}

public class CoreUsage
{
    public string platform_id { get; set; }
    public int players { get; set; }

    public double share { get; set; }
}

public class DataEnvelope<T>
{
    public T data { get; set; }
}

public enum RateOutcome
{
    Ok,
    UnknownCore,
    RateLimited,
    Unavailable,
    Failed
}

public record RateResult(RateOutcome Outcome, string Message)
{
    public bool Ok => this.Outcome == RateOutcome.Ok;
}
