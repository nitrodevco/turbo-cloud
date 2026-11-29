using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Primitives.Rooms.Grains;

public interface IRoomDirectoryGrain : IGrainWithStringKey
{
    /// <summary>
    /// The listing keys changed since <paramref name="epoch"/>/<paramref name="sinceSequence"/>,
    /// with live info for every active room when <paramref name="includeActiveRooms"/> is set.
    /// </summary>
    public Task<RoomListingViewSnapshot> GetListingViewAsync(
        Guid epoch,
        long sinceSequence,
        bool includeActiveRooms,
        CancellationToken ct
    );

    /// <summary>Records changes to persisted room data that cached listings must drop.</summary>
    public Task PublishListingChangesAsync(IReadOnlyCollection<string> keys, CancellationToken ct);
    public Task<int> GetRoomPopulationAsync(RoomId roomId, CancellationToken ct);

    /// <summary>
    /// How many players are in each of <paramref name="roomIds"/> right now, zero for a room
    /// nobody is in or that is not loaded: one call for a caller weighing several rooms.
    /// </summary>
    public Task<ImmutableDictionary<RoomId, int>> GetRoomPopulationsAsync(
        ImmutableArray<RoomId> roomIds,
        CancellationToken ct
    );

    /// <summary>
    /// The players in a room right now, as their presences reported entering and leaving. Asking
    /// does not wake the room, which a call on the room grain would.
    /// </summary>
    public Task<ImmutableArray<PlayerId>> GetRoomPlayersAsync(RoomId roomId, CancellationToken ct);
    public Task UpsertActiveRoomAsync(RoomInfoSnapshot snapshot, CancellationToken ct);

    /// <param name="roomId">The room that deactivated.</param>
    /// <param name="listingChanged">
    /// Whether its navigator data changed while active. The live copy covered it until now, so
    /// the listings it appears in are published as changed.
    /// </param>
    public Task RemoveActiveRoomAsync(RoomId roomId, bool listingChanged, CancellationToken ct);
    public Task AddPlayerToRoomAsync(PlayerId playerId, RoomId roomId, CancellationToken ct);
    public Task RemovePlayerFromRoomAsync(PlayerId playerId, RoomId roomId, CancellationToken ct);
    public Task<RoomId?> GetRandomPopulatedRoomAsync(CancellationToken ct);

    /// <summary>
    /// A friend finding room for the player: a random room with players in it that someone else
    /// owns and the player is not in. Null when there is none.
    /// </summary>
    public Task<RoomId?> GetFriendFindingRoomAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>
    /// Every room that is loaded right now. It is the set to push a change to when the change
    /// only matters to rooms already holding something: a room that is not loaded reads whatever
    /// is current the next time it loads, so telling it would be waking it for nothing.
    /// </summary>
    public Task<ImmutableArray<RoomId>> GetActiveRoomIdsAsync(CancellationToken ct);

    /// <summary>
    /// Which of <paramref name="roomIds"/> are loaded right now, for a caller that has a few
    /// rooms to tell and not the hotel: a shared wired variable asked for every loaded room on
    /// each change, to find the two that use it.
    /// </summary>
    public Task<ImmutableArray<RoomId>> GetActiveAmongAsync(
        ImmutableArray<RoomId> roomIds,
        CancellationToken ct
    );
}
