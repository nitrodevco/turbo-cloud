namespace Turbo.Plugins;

/// <summary>An installed plugin this version of the server would not load, and why.</summary>
public sealed record PluginProblem(string Key, string Version, string Reason)
{
    /// <summary>
    /// The plugin and its version: another version of it is another problem, as somebody changed it since.
    /// </summary>
    public string Id => $"{Key}@{Version}";
}
