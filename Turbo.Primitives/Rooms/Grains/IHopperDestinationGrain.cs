using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Orleans.Concurrency;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Grains;

/// <summary>
/// Finds where a hopper sends a player, for every hopper in the hotel (one grain, keyed
/// <c>SingletonGrainId.GLOBAL</c>). Finding it is a query, and a room must not wait on a query:
/// the hopper tells this grain and goes on, and the answer is told back to it.
/// </summary>
public interface IHopperDestinationGrain : IGrainWithStringKey
{
    /// <summary>
    /// Picks, at random, another room where a hopper of furniture definition
    /// <paramref name="definitionId"/> stands (its own or lent by the Builders Club) and whose
    /// door would let the player in (open to everyone, not hidden by the Builders Club, not
    /// full, the player not banned), and one such hopper there for them to arrive in. The
    /// answer, a room or none, goes to the hopper they stepped into as a
    /// <c>HopperDestinationInteraction</c> carrying <paramref name="searchId"/>; nothing is
    /// returned. It holds no state, so requests run side by side.
    /// </summary>
    [AlwaysInterleave]
    public Task FindDestinationAsync(
        int definitionId,
        RoomId fromRoomId,
        RoomObjectId hopperId,
        PlayerId playerId,
        int searchId,
        CancellationToken ct
    );
}
