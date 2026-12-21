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
    /// Whether the rows the plugin gave whose items its pack no longer has are deleted, in the
    /// sections that allow it (<see cref="IContentSection.Prunes"/>): only a row still as
    /// given, and only what its section would take back.
    /// </summary>
    public bool Prune { get; init; }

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

    /// <summary>
    /// The catalog page of this hotel that a page of the plugin's is first put under when its
    /// pack names none the hotel has: null makes such a page a tab. Where a page sits is
    /// staff's from then on, so it is asked only as a page is made.
    /// </summary>
    public int? CatalogParentId { get; init; }

    /// <summary>
    /// Whether the catalog is published once the plugin's pages are saved, which takes every
    /// unpublished edit live with them, staff's own included.
    /// </summary>
    public bool PublishCatalog { get; init; }
}
