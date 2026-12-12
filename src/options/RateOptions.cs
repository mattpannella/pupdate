using CommandLine;

namespace Pannella.Options;

[Verb("rate", HelpText = "Rate a core (1-5 stars), or show its rating")]
public class RateOptions : BaseOptions
{
    [Option('c', "core", Required = true, HelpText = "The core to rate.")]
    public string CoreName { get; set; }

    [Option('s', "stars", Required = false, HelpText = "Your rating, 1 to 5.")]
    public int? Stars { get; set; }

    [Option("withdraw", Required = false, HelpText = "Withdraw your rating.")]
    public bool Withdraw { get; set; }
}
