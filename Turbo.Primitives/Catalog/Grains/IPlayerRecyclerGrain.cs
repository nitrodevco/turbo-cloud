using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Catalog.Grains;

/// <summary>
/// A player's recycler (the catalogue's <c>recycler</c> page): furni traded in for one prize.
/// Keyed by the player id, so two recycles of the same furni run one after the other.
/// </summary>
public interface IPlayerRecyclerGrain : IGrainWithIntegerKey
{
    /// <summary>Whether the recycler is open to the player, closed, or cooling down.</summary>
    Task<RecyclerStatusSnapshot> GetStatusAsync(CancellationToken ct);

    /// <summary>
    /// The prize table: every level that has a prize this hotel's furni can give, highest level
    /// first as Habbo sends it. The client lists them in this order and shows the first prize.
    /// </summary>
    Task<ImmutableArray<RecyclerPrizeLevelSnapshot>> GetPrizesAsync(CancellationToken ct);

    /// <summary>
    /// Uses up <paramref name="itemIds"/> (one per slot, each recyclable and held by the player),
    /// takes the cost and gives one prize. All or nothing: a recycle that fails leaves the furni
    /// and the balance as they were.
    /// </summary>
    Task<RecyclerResultSnapshot> RecycleAsync(
        ImmutableArray<RoomObjectId> itemIds,
        CancellationToken ct
    );
}
