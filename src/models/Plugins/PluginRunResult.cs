namespace Pannella.Models.Plugins;

public enum PluginRunResult
{
    Completed,
    NeedsInput,
    Failed,
    NotFound,
    MissingPaths,
    Unsupported
}
