using System.Globalization;
using Pannella.Models.Ratings;
using Pannella.Services;

namespace Pannella.Helpers;

internal static class RatingsText
{
    private const int BAR_WIDTH = 20;
    private const int MAX_STARS = 5;

    private const string TUI_FULL = "★";
    private const string TUI_EMPTY = "☆";

    private static string Full => ServiceHelper.InteractiveTui ? TUI_FULL : "*";
    private static string Empty => ServiceHelper.InteractiveTui ? TUI_EMPTY : "-";

    public static string Stars(int filled)
    {
        filled = Math.Clamp(filled, 0, MAX_STARS);

        return string.Concat(Enumerable.Repeat(Full, filled)) + string.Concat(Enumerable.Repeat(Empty, MAX_STARS - filled));
    }

    public static string Compact(string coreId) =>
        RatingsService.TryGetRating(coreId, out double average, out int count)
            ? $"{Number(average)} ({count})"
            : string.Empty;

    public static string Summary(string coreId, RatingQuestion question)
    {
        if (RatingsService.TryGetAverage(coreId, question, out double average, out int count))
        {
            string stars = IsStarQuestion(question) ? $"{Stars((int)Math.Round(average, MidpointRounding.AwayFromZero))} " : string.Empty;

            return $"{stars}{Number(average)} from {count} {(count == 1 ? "rating" : "ratings")}";
        }

        int total = RatingsService.GetTally(coreId, question.key).Values.Sum();

        return total == 0 ? "No ratings yet" : $"{total} {(total == 1 ? "answer" : "answers")}";
    }

    public static List<string> Breakdown(string coreId, RatingQuestion question)
    {
        var tally = RatingsService.GetTally(coreId, question.key);
        var choices = question.choices.Any(choice => choice.score != null)
            ? question.choices.OrderByDescending(choice => choice.score ?? double.MinValue).ToList()
            : question.choices;
        int max = Math.Max(1, tally.Values.DefaultIfEmpty(0).Max());
        int labelWidth = choices.Select(choice => ChoiceLabel(question, choice).Length).DefaultIfEmpty(0).Max();

        return choices.Select(choice =>
        {
            int n = tally.GetValueOrDefault(choice.key);
            string bar = new string('█', (int)Math.Round((double)BAR_WIDTH * n / max));

            return $"{ChoiceLabel(question, choice).PadRight(labelWidth)}  {bar.PadRight(BAR_WIDTH)}  {n}";
        }).ToList();
    }

    public static string Mine(string coreId, RatingQuestion question)
    {
        string key = RatingsService.GetMine(coreId, question.key);

        if (string.IsNullOrEmpty(key))
        {
            return "not rated";
        }

        return question.choices.FirstOrDefault(choice => choice.key == key) is { } chosen
            ? ChoiceLabel(question, chosen)
            : key;
    }

    public static string ChoiceLabel(RatingQuestion question, RatingChoice choice) =>
        IsStarQuestion(question) && int.TryParse(choice.key, out int n) && n is >= 1 and <= MAX_STARS
            ? Stars(n)
            : Label(choice);

    public static string Label(RatingChoice choice) => string.IsNullOrEmpty(choice.label) ? choice.key : choice.label;

    private static bool IsStarQuestion(RatingQuestion question) => question?.key == RatingsService.RATING;

    private static string Number(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);
}
