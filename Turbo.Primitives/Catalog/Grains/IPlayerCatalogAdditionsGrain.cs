using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Orleans;

namespace Turbo.Primitives.Catalog.Grains;

/// <summary>
/// Which offers of the catalogue's new additions page (<see cref="CatalogNewAdditions"/>) a player
/// has been shown.
/// </summary>
public interface IPlayerCatalogAdditionsGrain : IGrainWithIntegerKey
{
    /// <summary>Whether any of these was not on the page when the player last opened it.</summary>
    Task<bool> HasUnseenAsync(ImmutableArray<int> offerIds, CancellationToken ct);

    /// <summary>
    /// The player has opened the page, which lists these. Only these are remembered: an offer taken
    /// off the page is new again when it comes back.
    /// </summary>
    Task MarkSeenAsync(ImmutableArray<int> offerIds, CancellationToken ct);
}
