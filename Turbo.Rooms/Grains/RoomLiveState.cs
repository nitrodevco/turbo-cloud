using System;
using System.Collections.Generic;
using Turbo.Primitives.Commands.Snapshots;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Snapshots.Chat;
using Turbo.Primitives.Rooms.Snapshots.Furniture;
using Turbo.Primitives.Rooms.Snapshots.Mapping;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Rooms.Grains;

internal sealed class RoomLiveState
{
    public required RoomId RoomId { get; init; }
    public RoomSnapshot RoomSnapshot { get; set; } = default!;

    /// <summary>The owner's account level when the room loaded; it sizes the wired usage cap.</summary>
    public int OwnerAccountLevel { get; set; } = PlayerAccountLevel.DEFAULT;

    public RoomItemIndex ItemsById { get; } = new();

    /// <summary>
    /// Counts up each time an item enters or leaves the room, on the map or off it, or is given
    /// another logic; caches of "which of these are here" key on it.
    /// </summary>
    public long ItemsVersion => ItemsById.Version + OffMapItems.Version;

    /// <inheritdoc cref="RoomOffMapItems"/>
    public RoomOffMapItems OffMapItems { get; } = new();

    /// <summary>The virtual wired items that changed, and those removed, since the last hand-over.</summary>
    public HashSet<RoomObjectId> DirtyVirtualWiredItemIds { get; } = [];
    public HashSet<RoomObjectId> RemovedVirtualWiredItemIds { get; } = [];

    /// <summary>Whether the room has read its virtual wired items.</summary>
    public bool IsVirtualWiredLoaded { get; set; }

    /// <summary>
    /// Furni the room's load left out because they failed to come in. Their rows still name this
    /// room, so their ids are taken (<c>RoomFurniModule.NextBuildersClubItemId</c>).
    /// </summary>
    public HashSet<RoomObjectId> LeftOutItemIds { get; } = [];
    public Dictionary<RoomObjectId, IRoomAvatar> AvatarsByObjectId { get; } = [];
    public Dictionary<PlayerId, RoomObjectId> AvatarsByPlayerId { get; } = [];
    public Dictionary<int, RoomObjectId> AvatarsByPetId { get; } = [];
    public Dictionary<int, RoomObjectId> AvatarsByBotId { get; } = [];

    /// <summary>
    /// The pets and bots among <see cref="AvatarsByObjectId"/>, kept as they attach and detach,
    /// so the ticks that walk them every boundary do not filter every avatar in the room.
    /// </summary>
    public List<IRoomPet> Pets { get; } = [];
    public List<IRoomBot> Bots { get; } = [];
    public Dictionary<PlayerId, string> OwnerNamesById { get; } = [];

    /// <summary>
    /// Plugins' holds and watchers' holds on the room, each until when (room time, ms): while one
    /// runs the room neither unloads nor goes dormant (<c>RoomGrain.HoldAsync</c>).
    /// </summary>
    public Dictionary<RoomHoldKey, long> Holds { get; } = [];

    public RoomModelSnapshot? Model { get; internal set; } = null;
    public Altitude[] TileHeights { get; internal set; } = [];
    public short[] TileEncodedHeights { get; internal set; } = [];
    public RoomTileFlags[] TileFlags { get; internal set; } = [];
    public RoomObjectId[] TileHighestFloorItems { get; internal set; } = [];
    public HashSet<RoomObjectId>[] TileFloorStacks { get; internal set; } = [];
    public HashSet<RoomObjectId>[] TileAvatarStacks { get; internal set; } = [];

    public HashSet<PlayerId> PlayerIdsWithRights { get; } = [];

    /// <summary>
    /// In a group homeroom, each player's rank as the group last answered it, null for one with
    /// none; see <c>RoomSecurityModule.GetGroupRankAsync</c> for what forgets an entry.
    /// </summary>
    public Dictionary<PlayerId, GuildMemberRank?> GroupRankByPlayerId { get; } = [];

    public Dictionary<PlayerId, DateTime> MutedUntilByPlayerId { get; } = [];
    public Dictionary<PlayerId, DateTime> BannedUntilByPlayerId { get; } = [];
    public Dictionary<string, PlayerId> DoorbellRingersByName { get; } =
    [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// The room's line for a place, in arrival order: who it would let in but for its being full,
    /// waiting blind or watching (<c>RoomQueueModule</c>).
    /// </summary>
    public List<RoomQueueEntry> Queue { get; } = [];

    /// <summary>
    /// The places kept for players whose turn came, or who walk in again (a reload of a full
    /// room): each counts as taken for everyone else, and lets its player past the full room and
    /// its door, until it runs out.
    /// </summary>
    public Dictionary<PlayerId, RoomHeldPlace> HeldPlaces { get; } = [];
    public bool IsRoomMuted { get; internal set; } = false;

    /// <summary>Set once deletion starts: no new entries, and hydration must not resurrect it.</summary>
    public bool IsDeleting { get; internal set; } = false;
    public HashSet<string> FilterWords { get; } = [with(StringComparer.OrdinalIgnoreCase)];
    public Dictionary<RoomObjectId, FriendFurniLockRequest> PendingFriendFurniLocks { get; } = [];

    /// <summary>Nest breedings awaiting the owners' answers, keyed by the nest item.</summary>
    public Dictionary<RoomObjectId, NestBreedingSession> PendingNestBreedings { get; } = [];

    /// <summary>Monsterplant breedings awaiting the invited owner, keyed by the requesting plant.</summary>
    public Dictionary<int, PlantBreedingRequest> PendingPlantBreedings { get; } = [];
    public bool IsFilterLoaded { get; internal set; } = false;
    public bool IsPetsLoaded { get; internal set; } = false;
    public bool IsBotsLoaded { get; internal set; } = false;
    public HashSet<PlayerId> PlayerIdsWhoRated { get; } = [];

    /// <summary>Navigator-visible data changed since the room became active.</summary>
    public bool IsListingChanged { get; internal set; } = false;

    public HashSet<int> DirtyHeightTileIds { get; set; } = [];

    /// <summary>
    /// What each dirty tile's encoded height was when it was last sent, so a tile that changes and
    /// changes back before the flush (a furni lifted and put down by a rotation) is not resent.
    /// </summary>
    public Dictionary<int, short> DirtyHeightSentValues { get; set; } = [];
    public HashSet<RoomObjectId> DirtyItemIds { get; set; } = [];

    /// <summary>
    /// Every furni as the room read it from the database, by id: what a wired menu rollback puts
    /// back. Taken once, when the furni is loaded.
    /// </summary>
    public Dictionary<RoomObjectId, RoomItemSnapshot> LoadedItemSnapshots { get; } = [];

    /// <summary>
    /// Set by a rollback on its way out: furni changes are no longer handed to persistence, so
    /// nothing that moves before the room unloads writes over what the rollback put back.
    /// </summary>
    public bool IsDiscardingItemChanges { get; internal set; } = false;

    /// <summary>Pets and bots whose row is out of date, by pet or bot id; handed over with the items.</summary>
    public HashSet<int> DirtyPetIds { get; } = [];
    public HashSet<int> DirtyBotIds { get; } = [];

    /// <summary>
    /// Chat lines not yet handed to the persistence grain, oldest first, bounded by
    /// <c>RoomConfig.MaxPendingChatlogs</c>.
    /// </summary>
    public Queue<RoomChatlogSnapshot> PendingChatlogs { get; } = new();

    /// <summary>
    /// Command uses not yet handed to the persistence grain, oldest first, bounded by
    /// <c>RoomConfig.MaxPendingCommandLogs</c>.
    /// </summary>
    public Queue<CommandLogSnapshot> PendingCommandLogs { get; } = new();

    /// <summary>
    /// Wired log lines not yet handed to the persistence grain, oldest first, bounded by
    /// <c>WiredConfig.MaxRoomLogEntries</c> as the log itself is.
    /// </summary>
    public Queue<WiredRoomLogEntrySnapshot> PendingWiredLogs { get; } = new();

    /// <summary>
    /// Users who left, by the room index they had, oldest first in
    /// <see cref="DepartedAvatarOrder"/> (<c>RoomAvatarModule.TryGetDeparted</c>), each as it
    /// was when it left.
    /// </summary>
    public Dictionary<RoomObjectId, IRoomAvatar> DepartedAvatars { get; } = [];
    public Queue<RoomObjectId> DepartedAvatarOrder { get; } = new();

    public HashSet<RoomObjectId> DirtyFloorItemIds { get; set; } = [];
    public HashSet<RoomObjectId> DirtyWallItemIds { get; set; } = [];

    public Dictionary<RoomPropertyType, string> RoomProperties { get; } = [];

    public bool IsMapReady { get; internal set; } = false;
    public bool IsFurniLoaded { get; internal set; } = false;
    public bool IsTileComputationPaused { get; internal set; } = false;
    public bool IsRightsLoaded { get; internal set; } = false;
    public bool IsMutesLoaded { get; internal set; } = false;
    public bool IsBansLoaded { get; internal set; } = false;

    public long EpochMs { get; set; } = 0;
    public long NextAvatarBoundaryMs { get; set; } = 0;
    public long NextRollerBoundaryMs { get; set; } = 0;

    /// <summary>The roller cycle the rollers last moved on.</summary>
    public long LastRollerMoveMs { get; set; } = 0;
    public long NextWiredBoundaryMs { get; set; } = 0;

    /// <summary>When each player was last told a wired placement failed (Place Temporary Furni).</summary>
    public Dictionary<PlayerId, long> WiredPlacementFailureNotifiedMs { get; } = [];

    /// <summary>
    /// Who said <c>:mutepets</c> here: pets' lines are not sent to them while the room is loaded.
    /// </summary>
    public HashSet<PlayerId> PetsMutedBy { get; } = [];

    /// <summary>
    /// Who said <c>:mutebots</c> here: bots' lines are not sent to them while the room is loaded.
    /// </summary>
    public HashSet<PlayerId> BotsMutedBy { get; } = [];

    /// <summary>When the room next hands what changed to its persistence grain.</summary>
    public long NextPersistenceBoundaryMs { get; set; } = 0;
}
