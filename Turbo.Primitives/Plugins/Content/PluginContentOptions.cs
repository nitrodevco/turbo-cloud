using Turbo.Primitives.Players;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// How a plugin's content is installed. <see cref="Actor"/> is who installs it, for each editor's
/// history (0: the hotel itself, as a linked repository updating on its own). With
/// <see cref="Overwrite"/>, a row the hotel keeps as its own, or that staff changed since the
/// plugin gave it, takes the plugin's value.
/// </summary>
public sealed record PluginContentOptions(PlayerId Actor, bool Overwrite = false)
{
    /// <summary>
    /// The player the plugin's rooms are built for, by name. Null leaves it as the hotel
    /// remembers for the plugin: whoever staff last named, and the hotel's owner until they name
    /// someone. Empty goes back to the hotel's owner.
    /// </summary>
    public string? RoomOwner { get; init; }

    /// <summary>
    /// Whether a room is built without the furni the hotel lacks, which it then never gets,
    /// rather than waiting for them.
    /// </summary>
    public bool RoomsWithoutMissingFurni { get; init; }
}
