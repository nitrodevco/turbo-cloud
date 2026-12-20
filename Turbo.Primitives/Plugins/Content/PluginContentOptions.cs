using Turbo.Primitives.Players;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// How a plugin's content is installed. <see cref="Actor"/> is who installs it, for each editor's
/// history (0: the hotel itself, as a linked repository updating on its own). With
/// <see cref="Overwrite"/>, a row the hotel keeps as its own, or that staff changed since the
/// plugin gave it, takes the plugin's value.
/// </summary>
public sealed record PluginContentOptions(PlayerId Actor, bool Overwrite = false);
