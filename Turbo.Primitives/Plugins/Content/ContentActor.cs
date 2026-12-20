using Turbo.Primitives.Players;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// Who writes a plugin's content, for each editor's own history: the plugin it comes from, and
/// the staff member who installed or uninstalled it (0 when the hotel did, as a linked
/// repository updating on its own).
/// </summary>
public sealed record ContentActor(string PluginKey, PlayerId Player)
{
    /// <summary>How an editor that logs a name names the plugin: <c>plugin:&lt;key&gt;</c>.</summary>
    public string Name => $"plugin:{PluginKey}";
}
