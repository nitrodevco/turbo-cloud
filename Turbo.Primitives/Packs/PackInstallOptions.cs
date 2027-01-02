using System.Collections.Immutable;
using Turbo.Primitives.Packs.Enums;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Packs;

/// <summary>
/// How a pack is installed. <see cref="Actor"/> is who installs it, for each editor's history
/// (0: the hotel itself, as what waited is given).
/// </summary>
public sealed record PackInstallOptions(PlayerId Actor)
{
    /// <summary>
    /// What staff chose where the hotel differs from the pack (<see cref="PackConflict"/>), by
    /// section and then item key: true takes the pack's value, false leaves the hotel as it is.
    /// An item not named goes as its conflict does by itself: what staff changed takes the
    /// pack's value, and what is the hotel's own or was deleted stays so.
    /// </summary>
    public ImmutableDictionary<string, ImmutableDictionary<string, bool>> Choices { get; init; } =
        ImmutableDictionary<string, ImmutableDictionary<string, bool>>.Empty;

    /// <summary>
    /// Whether the rows the pack gave whose items it no longer has are deleted, in the sections
    /// that can (<see cref="IPruningContentSection"/>): only a row still as given, and only what
    /// its section lets go.
    /// </summary>
    public bool Prune { get; init; }

    /// <summary>
    /// The player the pack's rooms are built for, by name. Null leaves it as the hotel remembers
    /// for the pack: whoever staff last named, and the hotel's owner until they name someone.
    /// Empty goes back to the hotel's owner.
    /// </summary>
    public string? RoomOwner { get; init; }

    /// <summary>
    /// Whether a room is built without the furni the hotel lacks, which it then never gets,
    /// rather than waiting for them.
    /// </summary>
    public bool RoomsWithoutMissingFurni { get; init; }

    /// <summary>
    /// The catalog page of this hotel that a page of the pack's is first put under when it names
    /// none the hotel has: null makes such a page a tab. Where a page sits is staff's from then
    /// on, so it is asked only as a page is made.
    /// </summary>
    public int? CatalogParentId { get; init; }

    /// <summary>
    /// Whether the catalog is published once the pack's pages are saved, which takes every
    /// unpublished edit live with them, staff's own included.
    /// </summary>
    public bool PublishCatalog { get; init; }

    /// <summary>What staff chose for an item, null when they chose nothing for it.</summary>
    public bool? ChoiceOf(string section, string key) =>
        Choices.TryGetValue(section, out var chosen) && chosen.TryGetValue(key, out var take)
            ? take
            : null;
}
