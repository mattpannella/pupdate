using Pannella.Helpers;
using Pannella.Models.Ratings;
using Pannella.Options;
using Pannella.Services;

namespace Pannella;

internal static partial class Program
{
    private static void RunRate(RateOptions options)
    {
        var core = ServiceHelper.CoresService.GetCore(options.CoreName);

        if (core == null)
        {
            RateError($"Unknown core '{options.CoreName}'");
            return;
        }

        if (options.Withdraw && options.Stars != null)
        {
            RateError("Use either --stars or --withdraw, not both.");
            return;
        }

        if (options.Stars is < 1 or > 5)
        {
            RateError("--stars must be from 1 to 5.");
            return;
        }

        var question = RatingsService.EnsureLoaded() ? RatingsService.RatingQuestion : null;

        if (question == null)
        {
            RateError(RatingsService.UNAVAILABLE);
            return;
        }

        if (options.Stars == null && !options.Withdraw)
        {
            PrintRating(core.id, question);
            return;
        }

        if (!RatingsService.CanRate(core))
        {
            RateError("Only cores in the online inventory can be rated.");
            return;
        }

        string choice = options.Withdraw ? string.Empty : options.Stars!.Value.ToString();

        if (choice != string.Empty && question.choices.All(c => c.key != choice))
        {
            RateError($"'{choice}' isn't one of the rating choices.");
            return;
        }

        var result = RatingsService.Rate(core.id, question.key, choice);

        if (result.Ok)
        {
            Console.WriteLine(result.Message);
        }
        else
        {
            RateError(result.Message);
        }
    }

    private static void RateError(string message)
    {
        Console.Error.WriteLine(message);
        Environment.ExitCode = 1;
    }

    private static void PrintRating(string coreId, RatingQuestion question)
    {
        Console.WriteLine($"{coreId}: {RatingsText.Summary(coreId, question)}");

        foreach (string line in RatingsText.Breakdown(coreId, question))
        {
            Console.WriteLine($"  {line}");
        }

        Console.WriteLine($"Your rating: {RatingsText.Mine(coreId, question)}");
    }
}
