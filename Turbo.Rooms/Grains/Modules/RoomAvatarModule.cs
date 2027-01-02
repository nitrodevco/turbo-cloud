using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Policies;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Avatar;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Snapshots.Avatars;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor;

namespace Turbo.Rooms.Grains.Modules;

public sealed partial class RoomAvatarModule(RoomGrain roomGrain) : RoomGrainComponent(roomGrain)
{
    private int _nextObjectId = 0;

    /// <summary>
    /// The one-way gate each avatar is passing: a walk of their own ends the pass, so the gate is
    /// told of it.
    /// </summary>
    internal Dictionary<RoomObjectId, FurnitureOneWayDoorLogic> GatesByPassing { get; } = [];

    public async Task<IRoomAvatar> CreateAvatarFromPlayerAsync(
        ActionContext ctx,
        PlayerSummarySnapshot snapshot,
        RoomEntrySnapshot entry,
        CancellationToken ct
    )
    {
        var objectId = GetNextObjectId();
        var startX = MapModule.EntryX;
        var startY = MapModule.EntryY;
        var startRot = State.Model?.DoorRotation ?? Rotation.North;

        // Arriving through a teleporter or a hopper starts the player inside the one here rather
        // than at the door, when it is still here and free; otherwise they walk in the ordinary
        // way.
        var arrival = FindArrivalPoint(entry, out var arrivalItem);

        if (arrival is not null && arrivalItem is not null)
        {
            startX = arrivalItem.X;
            startY = arrivalItem.Y;
            startRot = arrivalItem.Rotation;
        }

        // Anyone else is placed by the arrival policies, asked now that every entry check has let
        // them in: where they appear and where they walk, never whether they come in.
        var placed = arrival is null
            ? await _roomGrain._policies.DecideRoomArrivalAsync(
                new RoomArrivalRequest(
                    snapshot.PlayerId,
                    _roomGrain.RoomId,
                    entry.Method,
                    entry.SourceRoomId,
                    entry.Extension
                ),
                RoomArrivalDecision.Door(startX, startY, startRot),
                ct
            )
            : null;

        // Read before the avatar is made, unlike the badges and the club below: the moderator
        // flag and the worn group go out with the avatar the moment it attaches. Habbo's own
        // Users message on entry already names the group (official client capture, 2026-10-13:
        // groupId 402778, groupName "[HIA] Agent ID V"); sent later, nobody would see it until
        // the player changed it.
        var permissionsTask = LoadPermissionsAsync(snapshot.PlayerId, ct);
        var guildTask = LoadFavouriteGuildAsync(snapshot.PlayerId, ct);

        var standingTask = LoadHomeroomStandingAsync(snapshot.PlayerId, ct);

        await Task.WhenAll(permissionsTask, guildTask, standingTask);

        var avatar = _roomGrain._avatarProvider.CreateAvatarFromPlayerSnapshot(objectId, snapshot);

        avatar.SetPermissions(await permissionsTask);

        var (guild, guildStatus) = await guildTask;

        if (avatar is IRoomPlayer player)
        {
            player.SetFavouriteGuild(
                guild?.GuildId ?? -1,
                guild is null ? WornGuildStatus.None : guildStatus,
                guild?.Name ?? string.Empty
            );
            player.SetHomeroomStanding(await standingTask);
        }

        // The client draws a worn group only from a badge code it was sent, and the people
        // already standing here asked for theirs before this player arrived: the code goes out
        // ahead of the avatar wearing it.
        if (guild is not null)
            await _roomGrain.SendComposerToRoomAsync(
                new HabboGroupBadgesMessageComposer { Guilds = [guild] },
                ct
            );

        avatar.SetRoomEntry(entry);

        // A start tile the avatar could not be put down on (off the map, closed, a furni nobody
        // stands on) is not used: the door is. Others standing there are no obstacle, as for a
        // teleport.
        if (
            placed is { SkipDoor: true }
            && MapModule.InBounds(placed.X, placed.Y)
            && MapModule.CanAvatarWalk(
                avatar,
                MapModule.ToIdx(placed.X, placed.Y),
                ignoreAvatars: true
            )
        )
        {
            startX = placed.X;
            startY = placed.Y;
            startRot = placed.Rotation;
        }

        avatar.NextTileId = MapModule.ToIdx(startX, startY);

        // Turned before it attaches: the Users the others get then already faces into the room,
        // as Habbo's does (official client capture, 2026-10-13 duo doorbell re-entry: Users
        // direction 2 for the one walking in, door direction 2).
        avatar.SetRotation(startRot);

        await ObjectModule.AttatchObjectAsync(avatar, ct);

        State.AvatarsByPlayerId[snapshot.PlayerId] = avatar.ObjectId;

        _roomGrain.WakeTick();

        if (arrival is not null && arrivalItem is not null)
        {
            await arrival.ReceiveArrivalAsync(avatar, ct);

            // Arriving in it is stepping onto it: "user walks on furni" fires for the teleport,
            // as it does for the other half of a pair in the same room (Wired Faculty tutorial
            // "Adding a Sandtrap effect to floor hatch teleports", 02/10/2026, which puts its exit
            // stack in the room the player arrives in).
            await NotifyWalkOnAsync(avatar, MapModule.ToIdx(arrivalItem.X, arrivalItem.Y), ct);
        }
        else if (placed?.WalkTo is { } goal)
            await WalkAvatarToAsync(avatar, goal.X, goal.Y, ct);

        // Four grains that answer from what they hold and never call a room, asked side by
        // side: each load only sets its own field on the avatar and logs its own failure.
        await Task.WhenAll(
            LoadBadgesAsync(avatar, ct),
            LoadHabboClubAsync(avatar, ct),
            LoadGuildMembershipsAsync(avatar, ct),
            LoadCustomFilterWordsAsync(avatar, ct)
        );

        return avatar;
    }

    /// <summary>
    /// The furni an entry names for the player to arrive in (a teleporter's far half, a hopper),
    /// when it stands in this room and can take them now. Only a furni that sent them names one.
    /// </summary>
    private IRoomArrivalLogic? FindArrivalPoint(RoomEntrySnapshot entry, out IRoomFloorItem? item)
    {
        item = null;

        if (
            entry.TeleportId <= 0
            || !FurniModule.TryGetFloorItem(entry.TeleportId, out var found)
            || found.Logic is not IRoomArrivalLogic { CanReceiveArrival: true } arrival
        )
            return null;

        item = found;

        return arrival;
    }

    /// <summary>
    /// The player's resolved permissions, for the room's synchronous rights checks. A player whose
    /// permissions could not be read holds none, which is the safe way round.
    /// </summary>
    private async Task<ResolvedPermissionsSnapshot> LoadPermissionsAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        try
        {
            return await _roomGrain
                ._grainFactory.GetPlayerPermissionGrain(playerId)
                .GetResolvedAsync(ct);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Could not load the permissions of player {PlayerId} entering room {RoomId}",
                playerId,
                _roomGrain.RoomId
            );

            return ResolvedPermissionsSnapshot.EMPTY;
        }
    }

    /// <summary>
    /// What the player is to the group whose homeroom this is. One whose rank could not be read
    /// is shown as none, and looked up again when their rights are next asked.
    /// </summary>
    private async Task<RoomGuildStandingType> LoadHomeroomStandingAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        try
        {
            return await SecurityModule.GetHomeroomStandingAsync(playerId, ct);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Could not load the group rank of player {PlayerId} entering room {RoomId}",
                playerId,
                _roomGrain.RoomId
            );

            return RoomGuildStandingType.None;
        }
    }

    /// <summary>
    /// A player in the room had their permissions change. Controlling every room changes their
    /// controller level, so that is worked out and sent again; the moderator flag reaches the room
    /// with the avatar's next update.
    /// </summary>
    public async Task SetPlayerPermissionsAsync(
        PlayerId playerId,
        ResolvedPermissionsSnapshot permissions,
        CancellationToken ct
    )
    {
        if (!TryGetPlayer(playerId, out var player))
            return;

        var controlledAny = player.Permissions.Has(PermissionNodes.Room.CONTROL_ANY);

        player.SetPermissions(permissions);

        if (permissions.Has(PermissionNodes.Room.CONTROL_ANY) != controlledAny)
            await SecurityModule.RefreshControllerLevelForPlayerAsync(playerId, ct);
    }

    /// <summary>The badges a player wears feed the "wearing badge" wired condition.</summary>
    private async Task LoadBadgesAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        if (avatar is not IRoomPlayer player)
            return;

        try
        {
            var badges = await _roomGrain
                ._grainFactory.GetPlayerBadgeGrain(player.PlayerId)
                .GetSelectedBadgesAsync(ct);

            player.SetBadges([.. badges.Select(x => x.BadgeCode)]);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Could not load the badges of player {PlayerId} entering room {RoomId}",
                player.PlayerId,
                _roomGrain.RoomId
            );
        }
    }

    /// <summary>
    /// The player's own word filter, which the room masks the chat it sends them with. Loaded on
    /// the way in, like the badges.
    /// </summary>
    private async Task LoadCustomFilterWordsAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        if (avatar is not IRoomPlayer player)
            return;

        try
        {
            player.SetCustomFilterWords(
                await _roomGrain
                    ._grainFactory.GetPlayerSettingsGrain(player.PlayerId)
                    .GetCustomFilterWordsAsync(ct)
            );
        }
        catch (Exception ex)
        {
            // Unread, the player sees chat unmasked, as before they set the filter.
            Logger.LogWarning(
                ex,
                "Could not load the word filter of player {PlayerId} entering room {RoomId}",
                player.PlayerId,
                _roomGrain.RoomId
            );
        }
    }

    /// <summary>
    /// The Habbo Club membership a player is standing here with, which the wired
    /// <c>@is_hc</c> variable reads. Loaded on the way in, like the badges: putting it on
    /// <c>PlayerSummarySnapshot</c> would add a grain call to every hot path that asks for a
    /// summary.
    /// </summary>
    private async Task LoadHabboClubAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        if (avatar is not IRoomPlayer player)
            return;

        try
        {
            var club = await _roomGrain
                ._grainFactory.GetPlayerSubscriptionGrain(player.PlayerId)
                .GetAsync(SubscriptionType.HabboClub, ct);

            player.SetHabboClubExpiresAt(club.ExpiresAt);
        }
        catch (Exception ex)
        {
            // A player whose membership could not be read is treated as holding none, which is
            // the safe way round: wired grants nothing it should not.
            Logger.LogWarning(
                ex,
                "Could not load the Habbo Club membership of player {PlayerId} entering room {RoomId}",
                player.PlayerId,
                _roomGrain.RoomId
            );
        }
    }

    /// <summary>
    /// The groups a player walks in a member of, which the group gate asks. Loaded on the way in,
    /// like the badges.
    /// </summary>
    private async Task LoadGuildMembershipsAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        if (avatar is not IRoomPlayer player)
            return;

        try
        {
            var memberships = await GrainFactory
                .GetPlayerGuildGrain(player.PlayerId)
                .GetMembershipsAsync(ct);

            player.SetGuildMemberships(memberships.Select(x => x.GroupId));
        }
        catch (Exception ex)
        {
            // Unread, the player is a member of none: a group gate stays shut to them.
            Logger.LogWarning(
                ex,
                "Could not load the groups of player {PlayerId} entering room {RoomId}",
                player.PlayerId,
                _roomGrain.RoomId
            );
        }
    }

    /// <summary>
    /// The group a player walks in wearing, or null for none. Loaded on the way in like the
    /// permissions: it feeds the two wired group boxes and the badge the client draws beside
    /// them, and putting it on <c>PlayerSummarySnapshot</c> would add a grain call to every hot
    /// path that asks for a summary.
    /// </summary>
    private async Task<(GuildSummarySnapshot?, WornGuildStatus)> LoadFavouriteGuildAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        try
        {
            var playerGuilds = GrainFactory.GetPlayerGuildGrain(playerId);
            var guildId = await playerGuilds.GetFavouriteGuildIdAsync(ct);

            if (guildId is not { } favourite)
                return (null, WornGuildStatus.None);

            var status = await playerGuilds.GetFavouriteGuildStatusAsync(ct);
            var guild = await _roomGrain
                ._grainFactory.GetGuildDirectoryGrain()
                .GetSummaryAsync(favourite, ct);

            return (guild, status);
        }
        catch (Exception ex)
        {
            // A player whose group could not be read wears none, which is the safe way round:
            // the wired group boxes grant nothing they should not.
            Logger.LogWarning(
                ex,
                "Could not load the favourite group of player {PlayerId} entering room {RoomId}",
                playerId,
                _roomGrain.RoomId
            );

            return (null, WornGuildStatus.None);
        }
    }

    /// <summary>
    /// A player in the room changed their own word filter: chat said from now on is masked for
    /// them with the new list.
    /// </summary>
    public Task SetPlayerCustomFilterWordsAsync(
        PlayerId playerId,
        List<string> words,
        CancellationToken ct
    )
    {
        if (TryGetPlayer(playerId, out var player))
            player.SetCustomFilterWords(words);

        return Task.CompletedTask;
    }

    /// <summary>
    /// A player in the room bought or extended their Habbo Club. Nothing is drawn for it; it is
    /// what <c>@is_hc</c> answers from. An expiry needs no such call, because the value is the
    /// moment it runs out.
    /// </summary>
    public Task SetPlayerHabboClubAsync(
        PlayerId playerId,
        DateTime? expiresAt,
        CancellationToken ct
    )
    {
        if (TryGetPlayer(playerId, out var player))
            player.SetHabboClubExpiresAt(expiresAt);

        return Task.CompletedTask;
    }

    /// <summary>
    /// A player in the room joined or left a group. Nothing is drawn for it; it is what a group
    /// gate answers their next step from, and what fires "Group membership changed".
    /// </summary>
    public async Task SetPlayerGuildMembershipsAsync(
        PlayerId playerId,
        ImmutableArray<GuildId> guildIds,
        CancellationToken ct
    )
    {
        if (!TryGetPlayer(playerId, out var player))
            return;

        var before = player.GuildMemberships;

        player.SetGuildMemberships(guildIds);

        foreach (var guildId in player.GuildMemberships.Except(before))
            await PublishMembershipAsync(guildId, joined: true);

        foreach (var guildId in before.Except(player.GuildMemberships))
            await PublishMembershipAsync(guildId, joined: false);

        Task PublishMembershipAsync(GuildId guildId, bool joined) =>
            _roomGrain.PublishRoomEventAsync(
                new PlayerGuildMembershipChangedEvent
                {
                    RoomId = _roomGrain.RoomId,
                    CausedBy = ActionContext.CreateForPlayer(playerId, _roomGrain.RoomId),
                    PlayerId = playerId,
                    GuildId = guildId,
                    Joined = joined,
                },
                ct
            );
    }

    /// <summary>
    /// A player in the room changed what they wear: the wired condition reads the new codes, and
    /// everyone in the room (the wearer too) sees them on the info stand.
    /// </summary>
    public Task SetPlayerBadgesAsync(
        PlayerId playerId,
        ImmutableArray<PlayerBadgeSnapshot> selectedBadges,
        CancellationToken ct
    )
    {
        if (!TryGetPlayer(playerId, out var player))
            return Task.CompletedTask;

        player.SetBadges([.. selectedBadges.Select(x => x.BadgeCode)]);

        return _roomGrain.SendComposerToRoomAsync(
            new HabboUserBadgesMessageComposer { PlayerId = playerId, Badges = selectedBadges },
            ct
        );
    }

    /// <summary>
    /// Takes a player's avatar out of the room and says so (<see cref="PlayerLeftEvent"/>),
    /// whichever way they go: leaving, the door tile, a kick, a ban or the room unloading.
    /// </summary>
    public async Task RemoveAvatarFromPlayerAsync(
        ActionContext ctx,
        PlayerId playerId,
        CancellationToken ct
    )
    {
        try
        {
            if (!TryGetPlayer(playerId, out var avatar))
                return;

            await ObjectModule.RemoveObjectAsync(ctx, avatar, ct, -1);

            State.AvatarsByPlayerId.Remove(playerId);

            // Keeps the group level cache to the people in the room; one who comes back is asked again.
            SecurityModule.ForgetGroupRank(playerId);

            await _roomGrain.PublishRoomEventAsync(
                new PlayerLeftEvent
                {
                    RoomId = _roomGrain.RoomId,
                    CausedBy = ctx,
                    PlayerId = playerId,
                    ObjectId = avatar.ObjectId,
                },
                ct
            );

            // Every way out ends here, so the place they leave goes to the room's line here.
            await QueueModule.AdmitAsync(ct);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to remove the avatar of player {PlayerId} from room {RoomId}",
                playerId,
                _roomGrain.RoomId
            );
        }
    }

    // Read access for the systems that are not this module (wired above all). They ask here
    // instead of reading the room state, so how avatars are indexed can change in one place.

    /// <summary>Every avatar in the room: players, pets and bots.</summary>
    public IReadOnlyCollection<IRoomAvatar> Avatars => State.AvatarsByObjectId.Values;

    public IEnumerable<IRoomPlayer> Players => Avatars.OfType<IRoomPlayer>();

    public bool TryGetAvatar(RoomObjectId objectId, [NotNullWhen(true)] out IRoomAvatar? avatar) =>
        State.AvatarsByObjectId.TryGetValue(objectId, out avatar);

    /// <summary>How many of the users who left the room are still known by name.</summary>
    private const int DEPARTED_NAMES_KEPT = 200;

    /// <summary>
    /// The name of a user (a player or a bot) who has left the room, for what still holds their
    /// room index: a delayed Username Placeholder printed a leaver's name (official client
    /// capture 2026-10-25T02-50-51, "D V=null U=a1" 10 s after the click, the user gone 2 s
    /// before), as the triggerer of Leaves Room is printed (wired matrix action.49.X5 "LV
    /// U=a2", trigger.23.R2 "P T=frank" for a bot picked up). The newest
    /// <see cref="DEPARTED_NAMES_KEPT"/> are kept.
    /// </summary>
    public bool TryGetDepartedName(RoomObjectId objectId, [NotNullWhen(true)] out string? name)
    {
        name = TryGetDeparted(objectId, out var avatar) ? avatar.Name : null;

        return name is not null;
    }

    /// <summary>
    /// A user who has left the room, as they were when they left: on no tile and in none of the
    /// room's lists, so only for reading. The stack their leaving fires reads them through it
    /// (<c>RoomWiredSystem.TryGetAvatarOrLeaver</c>).
    /// </summary>
    public bool TryGetDeparted(
        RoomObjectId objectId,
        [NotNullWhen(true)] out IRoomAvatar? avatar
    ) => State.DepartedAvatars.TryGetValue(objectId, out avatar);

    internal void RememberDeparted(IRoomAvatar avatar)
    {
        if (avatar is not (IRoomPlayer or IRoomBot))
            return;

        if (State.DepartedAvatars.TryAdd(avatar.ObjectId, avatar))
            State.DepartedAvatarOrder.Enqueue(avatar.ObjectId);
        else
            State.DepartedAvatars[avatar.ObjectId] = avatar;

        while (State.DepartedAvatarOrder.Count > DEPARTED_NAMES_KEPT)
            State.DepartedAvatars.Remove(State.DepartedAvatarOrder.Dequeue());
    }

    /// <summary>The avatars on a tile; none for a tile outside the room.</summary>
    public IEnumerable<IRoomAvatar> GetAvatarsOnTile(int tileIdx)
    {
        if (!MapModule.InBounds(tileIdx))
            yield break;

        foreach (var objectId in State.TileAvatarStacks[tileIdx])
        {
            if (State.AvatarsByObjectId.TryGetValue(objectId, out var avatar))
                yield return avatar;
        }
    }

    public bool HasAvatarOnTile(int tileIdx) =>
        MapModule.InBounds(tileIdx) && State.TileAvatarStacks[tileIdx].Count > 0;

    /// <summary>
    /// The avatars on any tile a floor item covers. With <paramref name="standingOnIt"/> only
    /// those the item actually carries count: the ones on a tile where it is the highest furni.
    /// </summary>
    public IEnumerable<IRoomAvatar> GetAvatarsOnItem(IRoomFloorItem item, bool standingOnIt = false)
    {
        if (!FurniModule.GetTileIdForFloorItem(item, out var tileIds))
            yield break;

        foreach (var tileIdx in tileIds)
        {
            if (standingOnIt && !FurniModule.IsHighestOnTile(item, tileIdx))
                continue;

            foreach (var avatar in GetAvatarsOnTile(tileIdx))
                yield return avatar;
        }
    }

    /// <summary>
    /// The avatar <paramref name="counts"/> takes that is closest to a tile and no further than
    /// <paramref name="maxDistance"/>; with <paramref name="inLineOnly"/>, only one on the tile's
    /// row or column.
    /// </summary>
    public bool TryGetNearestAvatar(
        int tileIdx,
        int maxDistance,
        Func<IRoomAvatar, bool> counts,
        out IRoomAvatar nearest,
        out int distance,
        bool inLineOnly = false
    )
    {
        nearest = null!;
        distance = int.MaxValue;

        var map = MapModule;
        var (x, y) = (map.GetX(tileIdx), map.GetY(tileIdx));

        foreach (var avatar in Avatars)
        {
            if (!counts(avatar) || (inLineOnly && avatar.X != x && avatar.Y != y))
                continue;

            var away = map.GetDistanceBetween(tileIdx, map.ToIdx(avatar.X, avatar.Y));

            if (away > maxDistance || away >= distance)
                continue;

            nearest = avatar;
            distance = away;
        }

        return nearest is not null;
    }

    /// <summary>
    /// Two avatars on the same tile or on touching ones, diagonals included: what passing a
    /// hand item, mounting or feeding a pet needs.
    /// </summary>
    public static bool AreAdjacent(IRoomAvatar a, IRoomAvatar b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) <= 1;

    /// <summary>
    /// The avatar of a player who is in the room. This is the one lookup from player id to
    /// avatar; modules, systems and wired boxes all come here instead of walking
    /// <c>AvatarsByPlayerId</c> and <c>AvatarsByObjectId</c> themselves.
    /// </summary>
    internal bool TryGetPlayer(PlayerId playerId, [NotNullWhen(true)] out IRoomPlayer? player)
    {
        player = null;

        if (
            playerId <= 0
            || !State.AvatarsByPlayerId.TryGetValue(playerId, out var objectId)
            || !TryGetAvatar(objectId, out var avatar)
            || avatar is not IRoomPlayer roomPlayer
        )
            return false;

        player = roomPlayer;

        return true;
    }

    /// <summary>
    /// A player's place in the room, null when they are not here. Players only: a bot has no
    /// player id to ask by. Reads the avatar as it is and never touches it.
    /// </summary>
    public RoomAvatarPositionSnapshot? GetPlayerPosition(PlayerId playerId) =>
        TryGetPlayer(playerId, out var avatar)
            ? new RoomAvatarPositionSnapshot
            {
                RoomId = State.RoomId,
                X = avatar.X,
                Y = avatar.Y,
                Z = avatar.Z,
                Rotation = avatar.Rotation,
                IsIdle = avatar.IsIdle,
                IsWalking = avatar.IsWalking,
            }
            : null;

    public async Task<bool> WalkAvatarToAsync(
        ActionContext ctx,
        int targetX,
        int targetY,
        CancellationToken ct
    )
    {
        // A player inside a teleporter asks to walk and is refused without stopping the walk
        // the teleporter itself has them on. A click on a tile there is no way to (furni, a
        // wall) leaves the walk the player is on alone, as Habbo does: the avatar keeps going
        // where it was going.
        if (
            ctx.PlayerId <= 0
            || !TryGetPlayer(ctx.PlayerId, out var avatar)
            || avatar.IsTeleporting
            || !CinematicSystem.Allows(ctx, WiredCameraFreedoms.Walk)
        )
            return false;

        var gate = GatesByPassing.GetValueOrDefault(avatar.ObjectId);

        gate?.BeginOwnWalk();

        var isWalking = await WalkAvatarToAsync(
            avatar,
            targetX,
            targetY,
            ct,
            keepWalkWhenRefused: true
        );

        if (gate is not null)
            await gate.EndOwnWalkAsync(isWalking);

        return isWalking;
    }

    public async Task<bool> WalkAvatarToAsync(
        RoomObjectId objectId,
        int targetX,
        int targetY,
        CancellationToken ct
    )
    {
        if (
            !TryGetAvatar(objectId, out var avatar)
            || !await WalkAvatarToAsync(avatar, targetX, targetY, ct)
        )
            return false;

        return true;
    }

    /// <summary>
    /// Sends an avatar walking to a tile. False, with the avatar stopped, when it cannot go: it
    /// is frozen or trapped, already there, or no way leads there. Those are ordinary answers, asked for by
    /// every pet and bot that looks for a tile, so they are guard clauses; they used to be thrown
    /// and caught here, which also hid any real failure of the walk behind the same false.
    /// <paramref name="keepWalkWhenRefused"/> keeps a walk the avatar is already on when the new
    /// one is refused (a player's own click), instead of stopping it.
    /// </summary>
    public async Task<bool> WalkAvatarToAsync(
        IRoomAvatar avatar,
        int targetX,
        int targetY,
        CancellationToken ct,
        bool keepWalkWhenRefused = false
    )
    {
        try
        {
            if (!TryStartWalk(avatar, targetX, targetY))
            {
                if (keepWalkWhenRefused && avatar.IsWalking)
                    return false;

                await StopWalkingAsync(avatar, ct);
                // Stopping clears the goal only of an avatar that was walking; a refused walk
                // from standing still must not leave its goal behind either.
                avatar.SetGoalTileId(-1);

                return false;
            }

            avatar.IsWalking = true;

            return true;
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Avatar {ObjectId} failed to set out for ({X}, {Y}) in room {RoomId}",
                avatar.ObjectId,
                targetX,
                targetY,
                _roomGrain.RoomId
            );

            await StopWalkingAsync(avatar, ct);

            return false;
        }
    }

    /// <summary>
    /// Whether it may set out on a walk: frozen neither by wired nor by a snowball, and not caught
    /// in a trap.
    /// </summary>
    private bool CanWalk(IRoomAvatar avatar) =>
        !avatar.IsFrozen
        && !FreezeSystem.IsFrozen(avatar.ObjectId)
        && NowMs() >= avatar.HeldUntilMs;

    private bool TryStartWalk(IRoomAvatar avatar, int targetX, int targetY)
    {
        if (!CanWalk(avatar))
            return false;

        var map = MapModule;

        // A goal off the map is refused by coordinate: its index can land on a real tile of the
        // next row, which the search would then happily walk to.
        if (!map.InBounds(targetX, targetY))
            return false;

        var goalTileId = map.ToIdx(targetX, targetY);
        var currentTileId = MapModule.TileOf(avatar);

        if (goalTileId == currentTileId)
            return false;

        // The goal changes only with a way to it: the search writes the path only when it finds
        // one, so a refused goal leaves the walk the avatar is on whole.
        if (!PathingSystem.TryFindPath(avatar, currentTileId, goalTileId, avatar.TilePath))
            return false;

        avatar.SetGoalTileId(goalTileId);

        return true;
    }

    /// <summary>
    /// Finds a new way to the walk's goal when a step on the way was blocked: someone stepped
    /// in front, or furni was put down. Each walk gets a few of these, so an avatar boxed in
    /// stops instead of re-planning every tick. False when the walk should stop.
    /// </summary>
    internal bool TryRerouteWalk(IRoomAvatar avatar)
    {
        if (!CanWalk(avatar) || !avatar.TryRerouteGoal())
            return false;

        var currentTileId = MapModule.TileOf(avatar);

        return avatar.GoalTileId != currentTileId
            && PathingSystem.TryFindPath(avatar, currentTileId, avatar.GoalTileId, avatar.TilePath);
    }

    /// <summary>
    /// Whether <paramref name="tileIdx"/> counts as closer to the goal of the avatar's walk: a walk
    /// moved there by wired goes on, and one moved elsewhere ends.
    /// </summary>
    internal bool IsCloserToGoal(IRoomAvatar avatar, int tileIdx)
    {
        var way = new List<int>();

        return PathingSystem.TryFindPath(avatar, tileIdx, avatar.GoalTileId, way)
            && PathingSystem.LengthOf(tileIdx, way) <= LongestCloserWay(avatar);
    }

    /// <summary>
    /// The longest way to the goal of the avatar's walk that still counts as closer, in
    /// <see cref="RoomPathingSystem.LengthOf"/>'s half steps: one straight step more than what is
    /// left after the step under way, both measured along the way and not across walls (official
    /// client capture 2026-12-27, lab ctx75 to ctx78, 2/2 each).
    /// </summary>
    internal int LongestCloserWay(IRoomAvatar avatar) =>
        PathingSystem.LengthOf(MapModule.TileOf(avatar), avatar.TilePath)
        + RoomPathingSystem.STRAIGHT_LENGTH;

    /// <summary>
    /// Ends the walk of an avatar just put on <paramref name="tileIdx"/> with its next step when the
    /// way left after that step is still longer than <paramref name="longestWay"/>.
    /// </summary>
    internal void EndWalkAfterNextStepIfFurther(IRoomAvatar avatar, int tileIdx, int longestWay)
    {
        if (avatar.TilePath.Count == 0)
            return;

        var nextTileId = avatar.TilePath[^1];
        var left =
            PathingSystem.LengthOf(tileIdx, avatar.TilePath)
            - PathingSystem.LengthOf(tileIdx, [nextTileId]);

        if (left <= longestWay)
            return;

        avatar.TilePath.Clear();
        avatar.TilePath.Add(nextTileId);
        avatar.SetGoalTileId(nextTileId);
    }

    /// <summary>
    /// Whether a pet or bot following an avatar on <paramref name="targetIdx"/> should look for a
    /// way to it now. After a search that found none it waits until the avatar moves or
    /// <c>RoomConfig.NpcFollowRetryMs</c> passes, since the room may have opened up meanwhile.
    /// </summary>
    internal static bool IsFollowDue(IRoomFollower follower, int targetIdx, long now) =>
        follower.FollowBlockedTileIdx != targetIdx || now >= follower.FollowRetryAtMs;

    /// <summary>Remembers how a follower's search for <paramref name="targetIdx"/> went.</summary>
    internal void RecordFollow(IRoomFollower follower, int targetIdx, bool found, long now)
    {
        follower.FollowBlockedTileIdx = found ? -1 : targetIdx;
        follower.FollowRetryAtMs = found ? 0 : now + RoomConfig.NpcFollowRetryMs;
    }

    public ImmutableArray<RoomAvatarSnapshot> GetAvatarSnapshots() =>
        [.. Avatars.Select(x => x.GetSnapshot())];

    public async Task StopWalkingAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        try
        {
            if (!avatar.IsWalking)
                return;

            avatar.IsWalking = false;
            avatar.NextMoveStepAtMs = 0;
            avatar.NextMoveUpdateAtMs = 0;
            avatar.PendingStopAtMs = 0;

            await ProcessNextAvatarStepAsync(avatar, ct);

            avatar.TilePath.Clear();
            avatar.NextTileId = -1;
            avatar.SetGoalTileId(-1);
            avatar.RemoveStatus(AvatarStatusType.Move);
            avatar.NeedsInvoke = true;
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to stop the avatar {ObjectId} in room {RoomId}",
                avatar.ObjectId,
                _roomGrain.RoomId
            );
        }
    }

    /// <summary>
    /// Ends the avatar's walk with the step it is taking: it lands where it was going and stands
    /// there, as at the end of any walk.
    /// </summary>
    internal static void EndWalkAfterStep(IRoomAvatar avatar)
    {
        avatar.TilePath.Clear();
        avatar.SetGoalTileId(-1);
    }

    public async Task ProcessNextAvatarStepAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        try
        {
            var nextTileId = avatar.NextTileId;

            if (nextTileId < 0)
                return;

            avatar.NextTileId = -1;

            var prevTileId = MapModule.ToIdx(avatar.X, avatar.Y);
            var (nextX, nextY) = MapModule.GetTileXY(nextTileId);

            // A pet or bot is created on the tile it is placed on, so its first step goes nowhere;
            // it still takes the tile, or it blocks nobody until it first moves.
            if (prevTileId == nextTileId)
            {
                if (!State.TileAvatarStacks[nextTileId].Contains(avatar.ObjectId))
                    MapModule.AddAvatarAtIdx(avatar, nextTileId, false);

                return;
            }

            var fromX = avatar.X;
            var fromY = avatar.Y;

            MapModule.RemoveAvatar(avatar, false);

            avatar.SetPosition(nextX, nextY);

            MapModule.AddAvatar(avatar, false);
            MapModule.UpdateHeightForAvatar(avatar);

            await PublishMovedAsync(avatar, fromX, fromY, ct);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Avatar {ObjectId} failed to finish its step in room {RoomId}; stopping the walk",
                avatar.ObjectId,
                _roomGrain.RoomId
            );

            await StopWalkingAsync(avatar, ct);
        }
    }

    /// <summary>
    /// Puts an avatar on a tile at once, without walking there: a teleport, or being carried or
    /// pushed. It is the one place that does it, so the furni left behind and the furni landed on
    /// always hear of it, as they do for a walked step. Whether the avatar may stand there is
    /// the caller's question (<see cref="RoomMapModule.CanAvatarWalk"/>); telling the room is
    /// the caller's too, since a wired move and a plain status update look different on the wire.
    /// <para>
    /// <paramref name="notifyFurni"/> is false for one caller only: a ridden pet, which is moved
    /// under its rider every step. The furni heard of the rider already; hearing of the pet as
    /// well would fire every walk-on trigger twice for one step.
    /// </para>
    /// </summary>
    public async Task RelocateAvatarAsync(
        IRoomAvatar avatar,
        int tileIdx,
        CancellationToken ct,
        bool notifyFurni = true
    )
    {
        var map = MapModule;

        // A walker is on the tile it steps onto, so it can be put back on the one it is leaving.
        if (!avatar.IsWalking && map.ToIdx(avatar.X, avatar.Y) == tileIdx)
            return;

        // Stopping finishes a step already under way, so where the avatar stands is read after.
        await StopWalkingAsync(avatar, ct);

        var sourceIdx = map.ToIdx(avatar.X, avatar.Y);

        if (sourceIdx == tileIdx)
            return;

        if (notifyFurni)
            await NotifyWalkOffAsync(avatar, sourceIdx, ct);

        var (targetX, targetY) = map.GetTileXY(tileIdx);
        var (fromX, fromY) = (avatar.X, avatar.Y);

        map.RemoveAvatarAtIdx(avatar, sourceIdx, false);
        avatar.SetPosition(targetX, targetY);
        map.AddAvatarAtIdx(avatar, tileIdx, false);
        map.UpdateHeightForAvatar(avatar);

        await PublishMovedAsync(avatar, fromX, fromY, ct);

        avatar.RemoveStatus(AvatarStatusType.Move);
        avatar.NeedsInvoke = true;
        avatar.MarkDirty();

        if (notifyFurni)
            await NotifyWalkOnAsync(avatar, tileIdx, ct, sourceIdx);
    }

    /// <summary>
    /// Pushes a walking avatar off the step it is taking, onto <paramref name="tileIdx"/>, without
    /// ending its walk (official client capture, 2026-10-14, Move/Rotate User on a walking
    /// user): the push replaces the step in progress and the walk goes on to its goal from where
    /// the push left it, so a push back onto the tile it came from walks it into the same push
    /// again. A push on the walk's last step ends the walk there. Whether the avatar may stand
    /// there is the caller's question, as for <see cref="RelocateAvatarAsync"/>.
    /// </summary>
    public async Task PushWalkingAvatarAsync(IRoomAvatar avatar, int tileIdx, CancellationToken ct)
    {
        var map = MapModule;
        var steppingTo = map.TileOf(avatar);
        var (fromX, fromY) = (avatar.X, avatar.Y);
        var lastStep = avatar.TilePath.Count == 0;

        // The step was taken on the map when it began: the avatar holds the tile it steps onto.
        await NotifyWalkOffAsync(avatar, steppingTo, ct);

        map.RemoveAvatarAtIdx(avatar, steppingTo, false);

        var (targetX, targetY) = map.GetTileXY(tileIdx);

        avatar.NextTileId = -1;
        avatar.SetPosition(targetX, targetY);
        map.AddAvatarAtIdx(avatar, tileIdx, false);
        map.UpdateHeightForAvatar(avatar);

        await PublishMovedAsync(avatar, fromX, fromY, ct);

        avatar.RemoveStatus(AvatarStatusType.Move);
        avatar.NeedsInvoke = true;
        avatar.MarkDirty();

        await NotifyWalkOnAsync(avatar, tileIdx, ct, steppingTo);

        if (
            lastStep
            || avatar.GoalTileId == tileIdx
            || avatar.GoalTileId < 0
            || !PathingSystem.TryFindPath(avatar, tileIdx, avatar.GoalTileId, avatar.TilePath)
        )
        {
            avatar.TilePath.Clear();

            return;
        }

        avatar.PendingStopAtMs = 0;
    }

    /// <summary>Tells the furni an avatar stands on that the avatar is leaving it.</summary>
    public Task NotifyWalkOffAsync(IRoomAvatar avatar, int tileIdx, CancellationToken ct) =>
        MapModule.TryGetHighestFloorItem(tileIdx, out var item)
            ? item.Logic.OnWalkOffAsync(avatar, ct)
            : Task.CompletedTask;

    /// <summary>
    /// Tells the furni on a tile that an avatar arrived on it. A bot coming onto the furni from
    /// a tile it does not cover has reached it, however it came (<see
    /// cref="RoomBotTickSystem.NotifyItemReachedAsync"/>); <paramref name="fromTileIdx"/> is the
    /// tile it came from, -1 for none.
    /// </summary>
    public async Task NotifyWalkOnAsync(
        IRoomAvatar avatar,
        int tileIdx,
        CancellationToken ct,
        int fromTileIdx = -1
    )
    {
        if (!MapModule.TryGetHighestFloorItem(tileIdx, out var item))
            return;

        await item.Logic.OnWalkOnAsync(avatar, ct);

        if (avatar is not IRoomBot bot)
            return;

        if (fromTileIdx >= 0)
        {
            var (fromX, fromY) = MapModule.GetTileXY(fromTileIdx);

            if (FloorFootprint.Of(item).DistanceTo(fromX, fromY) == 0)
                return;
        }

        await BotTickSystem.NotifyItemReachedAsync(bot, item, ct);
    }

    /// <summary>
    /// Furni that dresses a player (a mannequin, a clothing booth) changes their figure here.
    /// Told, never awaited: the player grain tells the presence, which comes back to this room
    /// to update the avatar, and a room waiting on that would be waiting on itself.
    /// </summary>
    public void ChangePlayerFigure(PlayerId playerId, string figure, AvatarGenderType gender) =>
        _roomGrain
            ._grainFactory.GetPlayerGrain(playerId)
            .SetFigureAsync(figure, gender, CancellationToken.None)
            .LogAndForget(
                Logger,
                "change the figure of player {PlayerId} from room {RoomId}",
                playerId,
                _roomGrain.RoomId
            );

    /// <summary>
    /// Puts a look on a player's avatar in this room only, or with null takes it off again, and
    /// tells the room. The player's saved figure is untouched, so leaving the room, a
    /// disconnect or a room that unloads can leave nobody in a look that is not theirs. Their own
    /// session is not told (room index -1): its figure is the saved one.
    /// </summary>
    public bool DressPlayerInRoom(PlayerId playerId, string? figure)
    {
        if (!TryGetPlayer(playerId, out var player) || player is not RoomPlayerAvatar avatar)
            return false;

        if (figure is null)
        {
            if (!avatar.TakeOffInRoom())
                return false;
        }
        else
        {
            avatar.WearInRoom(figure);
        }

        _roomGrain.SendComposerToRoomAndForget(
            new UserChangeMessageComposer
            {
                ObjectId = avatar.ObjectId,
                Figure = avatar.Figure,
                Gender = avatar.Gender,
                CustomInfo = avatar.Motto,
                AchievementScore = avatar.AchievementScore,
                Collectibles = avatar.Collectibles,
                BadgesRank = avatar.BadgesRank,
            }
        );

        return true;
    }

    public async Task<bool> UpdateAvatarWithPlayerAsync(
        PlayerSummarySnapshot snapshot,
        CancellationToken ct
    )
    {
        if (snapshot.PlayerId <= 0 || !TryGetPlayer(snapshot.PlayerId, out var avatarPlayer))
            return false;

        var previousName = avatarPlayer.Name;

        if (!avatarPlayer.UpdateWithPlayer(snapshot))
            return false;

        var change = new UserChangeMessageComposer
        {
            ObjectId = avatarPlayer.ObjectId,
            Figure = avatarPlayer.Figure,
            Gender = avatarPlayer.Gender,
            CustomInfo = avatarPlayer.Motto,
            AchievementScore = snapshot.AchievementScore,
            Collectibles = snapshot.Collectibles,
            BadgesRank = snapshot.BadgesRank,
        };

        // The player is told first as room index -1, which their own session, me menu icon and
        // landing view avatar take as theirs (SessionDataManager.as:443, MeMenuIconLoader.as:119,
        // AvatarImageWidget.as:80); official client captures: 9 of 9 own changes (figure 2,
        // achievement score 7), each followed by the room's.
        await GrainFactory.SendComposerToPlayerAsync(
            snapshot.PlayerId,
            change with
            {
                ObjectId = -1,
            },
            ct
        );

        _roomGrain.SendComposerToRoomAndForget(change);

        // A new name: each client renames the user by room index, and the player's own session
        // takes it as its name (AS3 1318 RoomUsersHandler.onUserNameChange :278,
        // SessionDataManager.onUserNameChange :517; UserNameChangedMessageParser reads webId, room
        // index, name).
        if (avatarPlayer.Name != previousName)
            _roomGrain.SendComposerToRoomAndForget(
                new UserNameChangedMessageComposer
                {
                    WebId = (int)snapshot.PlayerId,
                    Id = avatarPlayer.ObjectId.Value,
                    Name = avatarPlayer.Name,
                }
            );

        return true;
    }

    public Task<bool> SetAvatarDanceAsync(
        RoomObjectId objectId,
        AvatarDanceType danceType,
        CancellationToken ct
    )
    {
        if (objectId <= 0 || !TryGetAvatar(objectId, out var avatar) || !avatar.SetDance(danceType))
            return Task.FromResult(false);

        _roomGrain.SendComposerToRoomAndForget(
            new DanceMessageComposer { ObjectId = avatar.ObjectId, DanceType = avatar.DanceType }
        );

        PublishAction(avatar, AvatarActionType.Dance, (int)avatar.DanceType);

        return Task.FromResult(true);
    }

    /// <summary>
    /// Puts the effect on the avatar to keep, or takes it off with 0, and tells the room. The
    /// hotel's avatar effect policies (<see cref="IAvatarEffectPolicy"/>) decide what it wears when
    /// one is put on, and what each player is shown.
    /// </summary>
    public Task<bool> SetAvatarEffectAsync(
        RoomObjectId objectId,
        int effectId,
        CancellationToken ct
    ) => SetAvatarEffectAsync(objectId, effectId, AvatarEffectSource.Kept, ct);

    /// <summary>
    /// Puts back the effect the avatar kept under the one it wears
    /// (<see cref="IRoomAvatar.KeptEffectId"/>), none when it kept none.
    /// </summary>
    internal Task<bool> PutKeptEffectBackAsync(IRoomAvatar avatar, CancellationToken ct) =>
        SetAvatarEffectAsync(avatar.ObjectId, avatar.KeptEffectId, ct);

    /// <summary>
    /// Puts the effect on the avatar for <paramref name="source"/>, until
    /// <paramref name="endsAtMs"/> when it ends by itself. The clients show it
    /// <paramref name="showAfterMs"/> later; the avatar wears it at once.
    /// </summary>
    internal Task<bool> SetAvatarEffectAsync(
        RoomObjectId objectId,
        int effectId,
        AvatarEffectSource source,
        CancellationToken ct,
        int showAfterMs = 0,
        long endsAtMs = 0
    )
    {
        if (objectId <= 0 || !TryGetAvatar(objectId, out var avatar))
            return Task.FromResult(false);

        if (effectId > 0)
            effectId = DecideEffect(avatar, effectId);

        var shown = avatar.ShownEffectId;

        if (!avatar.SetEffect(effectId, source, endsAtMs))
            return Task.FromResult(false);

        SendEffectIfChanged(avatar, shown, showAfterMs);

        return Task.FromResult(true);
    }

    /// <summary>
    /// Puts a wired effect over the avatar (<c>@wired_effect</c>), or takes it off with 0, and
    /// tells the room. It covers what the avatar wears, but for an effect that covers it
    /// (<see cref="IRoomAvatar.EffectCoversWired"/>), and is kept nowhere but on the avatar, so
    /// taking it off shows the worn effect again. The avatar effect policies have their say as
    /// they do for a worn one.
    /// </summary>
    public Task<bool> SetAvatarWiredEffectAsync(
        RoomObjectId objectId,
        int effectId,
        CancellationToken ct
    )
    {
        if (objectId <= 0 || !TryGetAvatar(objectId, out var avatar))
            return Task.FromResult(false);

        if (effectId > 0)
            effectId = DecideEffect(avatar, effectId);

        var shown = avatar.ShownEffectId;

        if (!avatar.SetWiredEffect(effectId))
            return Task.FromResult(false);

        SendEffectIfChanged(avatar, shown);

        return Task.FromResult(true);
    }

    /// <summary>
    /// An effect that goes on or off under the one shown is not told to the room (official client
    /// capture 2026-12-23: a trampoline, a cross trainer and a team put theirs on and took them
    /// off under a wired effect with no AvatarEffect at all).
    /// </summary>
    private void SendEffectIfChanged(IRoomAvatar avatar, int shownBefore, int showAfterMs = 0)
    {
        if (avatar.ShownEffectId != shownBefore)
            SendEffectToRoom(avatar, showAfterMs);
    }

    private int DecideEffect(IRoomAvatar avatar, int effectId) =>
        _roomGrain._policies.DecideAvatarEffect(
            new AvatarEffectRequest(
                _roomGrain.RoomId,
                avatar.ObjectId,
                avatar.AvatarType,
                (avatar as IRoomPlayer)?.PlayerId,
                effectId
            )
        );

    /// <summary>
    /// The effect the avatar shows (<see cref="IRoomAvatar.ShownEffectId"/>), to everyone in the room: one packet for all, unless an avatar
    /// effect policy shows some players another, who are sent their own. The clients put it on
    /// <paramref name="showAfterMs"/> after they hear of it.
    /// </summary>
    internal void SendEffectToRoom(IRoomAvatar avatar, int showAfterMs = 0)
    {
        var composer = new AvatarEffectMessageComposer
        {
            ObjectId = avatar.ObjectId,
            EffectId = avatar.ShownEffectId,
            DelayMilliseconds = showAfterMs,
        };

        if (!_roomGrain._policies.ShowsAvatarEffects)
        {
            _roomGrain.SendComposerToRoomAndForget(composer);

            return;
        }

        List<(PlayerId Viewer, int EffectId)>? own = null;

        foreach (var viewer in Players)
        {
            var shown = ShownTo(
                viewer.PlayerId,
                avatar.ObjectId,
                avatar.AvatarType,
                (avatar as IRoomPlayer)?.PlayerId,
                avatar.ShownEffectId
            );

            if (shown != avatar.ShownEffectId)
                (own ??= []).Add((viewer.PlayerId, shown));
        }

        if (own is null)
        {
            _roomGrain.SendComposerToRoomAndForget(composer);

            return;
        }

        _roomGrain
            .SendComposerToRoomExceptAsync(
                composer,
                [.. own.Select(x => x.Viewer)],
                CancellationToken.None
            )
            .LogAndForget(_roomGrain._logger, "send an effect to room {RoomId}", _roomGrain.RoomId);

        foreach (var (viewer, shown) in own)
            _roomGrain
                ._grainFactory.SendComposerToPlayerAsync(
                    viewer,
                    composer with
                    {
                        EffectId = shown,
                    },
                    CancellationToken.None
                )
                .LogAndForget(_roomGrain._logger, "send an effect to player {PlayerId}", viewer);
    }

    /// <summary>The effect <paramref name="viewer"/> is shown on an avatar that wears <paramref name="effectId"/>.</summary>
    internal int ShownTo(
        PlayerId viewer,
        RoomObjectId objectId,
        RoomObjectType avatarType,
        PlayerId? playerId,
        int effectId
    ) =>
        _roomGrain._policies.ShowsAvatarEffects
            ? _roomGrain._policies.ShowAvatarEffect(
                new AvatarEffectView(
                    _roomGrain.RoomId,
                    viewer,
                    objectId,
                    avatarType,
                    playerId,
                    effectId
                )
            )
            : effectId;

    /// <summary>
    /// A player's own effect, put on only over nothing or over another effect they own. The
    /// hotel puts effects on avatars too (riding, a game team, a freeze) and none of them keeps
    /// what was worn, so an inventory effect must not overwrite one.
    /// </summary>
    public async Task<bool> SetPlayerEffectAsync(
        RoomObjectId objectId,
        int effectId,
        bool isCostume,
        ImmutableArray<int> ownedEffectIds,
        CancellationToken ct
    )
    {
        if (objectId <= 0 || effectId <= 0 || !TryGetAvatar(objectId, out var avatar))
            return false;

        if (avatar.EffectId != effectId)
        {
            if (avatar.EffectId != 0 && !ownedEffectIds.Contains(avatar.EffectId))
                return false;

            if (!await SetAvatarEffectAsync(objectId, effectId, ct))
                return false;
        }

        if (avatar is IRoomPlayer player)
            player.SetCostume(isCostume ? effectId : 0);

        return true;
    }

    /// <summary>Takes an effect off, but only if the avatar wears one of the given ones.</summary>
    public async Task<bool> ClearPlayerEffectIfAsync(
        RoomObjectId objectId,
        ImmutableArray<int> ownedEffectIds,
        CancellationToken ct
    )
    {
        if (objectId <= 0 || !TryGetAvatar(objectId, out var avatar))
            return false;

        if (avatar.EffectId <= 0 || !ownedEffectIds.Contains(avatar.EffectId))
            return false;

        return await SetAvatarEffectAsync(objectId, 0, ct);
    }

    public Task<bool> SetAvatarExpressionAsync(
        RoomObjectId objectId,
        AvatarExpressionType expressionType,
        CancellationToken ct
    )
    {
        if (objectId <= 0 || !TryGetAvatar(objectId, out var avatar))
            return Task.FromResult(false);

        // The idle expression is a request to sleep: the room sees a sleep update, not an
        // expression, and one already asleep does nothing (User Performs Action on Idle fired
        // for the first request and not for a second, official client capture 2026-12-14, 1/1).
        if (expressionType == AvatarExpressionType.Idle)
        {
            if (!avatar.IsIdle)
            {
                avatar.SetIdle(true);
                PublishIdleChanged(avatar);

                _roomGrain.SendComposerToRoomAndForget(
                    new SleepMessageComposer { ObjectId = avatar.ObjectId, IsSleeping = true }
                );
            }

            return Task.FromResult(true);
        }

        // A wave stops a dance first, as Habbo does (hhus, 2026-10-12: Dance 0, then the wave).
        if (
            expressionType == AvatarExpressionType.Wave
            && avatar.DanceType != AvatarDanceType.None
            && avatar.SetDance(AvatarDanceType.None)
        )
        {
            _roomGrain.SendComposerToRoomAndForget(
                new DanceMessageComposer
                {
                    ObjectId = avatar.ObjectId,
                    DanceType = avatar.DanceType,
                }
            );

            PublishAction(avatar, AvatarActionType.Dance, (int)avatar.DanceType);
        }

        avatar.SetExpression(expressionType, NowMs());

        _roomGrain.SendComposerToRoomAndForget(
            new ExpressionMessageComposer
            {
                ObjectId = avatar.ObjectId,
                ExpressionType = expressionType,
            }
        );

        // That the gesture's bubble comes with every one of them is inferred: the client only names
        // the bubble's type after it.
        if (expressionType == AvatarExpressionType.Expression67)
            _roomGrain.SendComposerToRoomAndForget(
                new SpecialSystemChatMessageComposer
                {
                    ObjectId = avatar.ObjectId,
                    ChatType = SpecialSystemChatType.Expression67,
                }
            );

        PublishAction(avatar, AvatarActionType.Expression, (int)expressionType);

        return Task.FromResult(true);
    }

    /// <summary>The avatar, a user or a bot, holds up a sign, which the room's vote counters count.</summary>
    public Task<bool> SetAvatarSignAsync(RoomObjectId objectId, int signType, CancellationToken ct)
    {
        if (objectId <= 0 || !TryGetAvatar(objectId, out var avatar))
            return Task.FromResult(false);

        avatar.AddStatus(AvatarStatusType.Sign, signType.ToString());

        PublishAction(avatar, AvatarActionType.Sign, signType);

        foreach (var counter in FurniModule.LogicsOf<FurnitureVoteCounterLogic>())
            counter.CountSign(avatar, signType);

        return Task.FromResult(true);
    }

    /// <summary>
    /// <c>RoomUseHabbicon</c>: every client draws the Habbicon over this avatar
    /// (<c>HabbiconController.onRoomUseHabbicon</c>). Nothing is kept on the avatar.
    /// </summary>
    public async Task<bool> ShowHabbiconAsync(
        RoomObjectId objectId,
        int habbiconId,
        CancellationToken ct
    )
    {
        if (objectId <= 0 || !TryGetAvatar(objectId, out var avatar))
            return false;

        await _roomGrain.SendComposerToRoomAsync(
            new RoomUseHabbiconMessageComposer
            {
                RoomIndex = avatar.ObjectId,
                HabbiconId = habbiconId,
            },
            ct
        );

        return true;
    }

    public Task<bool> LookToAsync(ActionContext ctx, int targetX, int targetY, CancellationToken ct)
    {
        if (!MapModule.InBounds(targetX, targetY))
            return Task.FromResult(false);

        return Task.FromResult(TurnTowards(ctx, targetX, targetY, headFirst: true));
    }

    /// <summary>
    /// Turns the player's avatar whole to face a tile: build 116's drag to turn, which sends the
    /// tile next to the avatar in the direction it was dragged round to. The target may lie off
    /// the map, an avatar at the edge turning outwards; only its direction counts.
    /// </summary>
    public Task<bool> TurnToAsync(
        ActionContext ctx,
        int targetX,
        int targetY,
        CancellationToken ct
    ) => Task.FromResult(TurnTowards(ctx, targetX, targetY, headFirst: false));

    /// <summary>
    /// Turns the avatar towards a tile. With <paramref name="headFirst"/> a target ahead or one
    /// octant either side turns the head only (a look); without, the whole avatar turns (a turn).
    /// </summary>
    private bool TurnTowards(ActionContext ctx, int targetX, int targetY, bool headFirst)
    {
        if (!TryGetPlayer(ctx.PlayerId, out var avatar))
            return false;

        // Turning mid-walk would fight the next step's rotation; the walk already faces its path.
        if (avatar.IsWalking || (avatar.X == targetX && avatar.Y == targetY))
            return false;

        var rotation = RotationExtensions.FromPoints(avatar.X, avatar.Y, targetX, targetY);

        // Official client capture: an avatar sitting or lying on a seat or bed turns neither head
        // nor body, but the room still gets its unchanged update when the target lies elsewhere.
        // A turn is only asked for by a client that already drew the avatar turned (the drag's
        // preview), so its update always goes, and turns the drawing back.
        if (IsHeldByFurni(avatar) || (!headFirst && avatar.HasStatus(AvatarStatusType.Lay)))
        {
            if (!headFirst || rotation != avatar.HeadRotation)
                avatar.MarkDirty();

            return headFirst;
        }

        // A target ahead or one octant either side turns the head only, the body stays; past the
        // head's reach the avatar turns whole, one sitting on the floor too (its sit is kept).
        if (
            headFirst
            && (
                rotation == avatar.Rotation
                || rotation == avatar.Rotation.Rotate(-1)
                || rotation == avatar.Rotation.Rotate(1)
            )
        )
            avatar.SetHeadRotation(rotation);
        // A floor sitter's body only faces a straight direction: past the head's reach to a
        // diagonal the head takes the diagonal and the body the straight one clockwise of it
        // (SW -> W, NW -> N, 2/2 each from facing east). Clockwise as the rule is inferred: it fits
        // both samples, the straight direction nearer the old body does not (SW would give S).
        else if (avatar.HasStatus(AvatarStatusType.Sit) && (int)rotation % 2 == 1)
        {
            avatar.SetBodyRotation(rotation.Rotate(1));
            avatar.SetHeadRotation(rotation);
        }
        else
            avatar.SetRotation(rotation);

        // A head turned off the body looks back to it a while later, as one turned by chat does;
        // one left on the body has nothing to look back from, and a chat look-back pending on it
        // is dropped.
        avatar.HeadRevertAtMs =
            avatar.HeadRotation == avatar.Rotation ? 0 : NowMs() + RoomConfig.LookToRevertMs;

        // The drag's preview drew the body on the diagonal too; the update that turns it back
        // goes even when the head and body ended where they were.
        if (!headFirst)
            avatar.MarkDirty();

        return true;
    }

    /// <summary>Whether the avatar sits or lies on a seat or bed, which holds it still.</summary>
    internal bool IsHeldByFurni(IRoomAvatar avatar)
    {
        if (!avatar.HasStatus(AvatarStatusType.Sit) && !avatar.HasStatus(AvatarStatusType.Lay))
            return false;

        return MapModule.TryGetHighestFloorItem(MapModule.ToIdx(avatar.X, avatar.Y), out var item)
            && (item.Logic.CanSit() || item.Logic.CanLay());
    }

    /// <summary>
    /// Marks the avatar active. An idle avatar wakes up, which the room sees as a sleep update.
    /// </summary>
    public void TouchAvatar(PlayerId playerId, long nowMs)
    {
        if (!TryGetPlayer(playerId, out var avatar))
            return;

        avatar.Touch(nowMs);

        if (!avatar.IsIdle)
            return;

        avatar.SetIdle(false);

        _roomGrain.SendComposerToRoomAndForget(
            new SleepMessageComposer { ObjectId = avatar.ObjectId, IsSleeping = false }
        );

        PublishIdleChanged(avatar);
    }

    /// <summary>
    /// Wakes the avatar and tells the room it is awake, whether it slept or not: what a wired
    /// freeze does before the effect (official client capture 2026-10-24, Freeze on an awake
    /// user: Sleep false, then AvatarEffect 218, 1/1).
    /// </summary>
    public void WakeAvatar(IRoomAvatar avatar)
    {
        avatar.Touch(NowMs());

        if (avatar.IsIdle)
        {
            avatar.SetIdle(false);
            PublishIdleChanged(avatar);
        }

        _roomGrain.SendComposerToRoomAndForget(
            new SleepMessageComposer { ObjectId = avatar.ObjectId, IsSleeping = false }
        );
    }

    /// <summary>
    /// Tells the room an avatar fell asleep or woke up: wired hears it as an action (User
    /// Performs Action fired Idle on falling asleep and Awake on waking up, official client
    /// capture 2026-12-14, 1/1 each), registered listeners as an
    /// <see cref="AvatarIdleChangedEvent"/>. Called once per transition, by the code that flips
    /// the flag. Queued, so it never blocks the caller.
    /// </summary>
    public void PublishIdleChanged(IRoomAvatar avatar)
    {
        PublishAction(avatar, AvatarActionType.Sleep, avatar.IsIdle ? 1 : 0);

        if (!EventModule.HasRegisteredListeners)
            return;

        EventModule
            .PublishToRegisteredAsync(
                new AvatarIdleChangedEvent
                {
                    RoomId = _roomGrain.RoomId,
                    CausedBy = CausedByAvatar(avatar),
                    ObjectId = avatar.ObjectId,
                    IsIdle = avatar.IsIdle,
                },
                CancellationToken.None
            )
            .LogAndForget(Logger, "publish an idle change in room {RoomId}", _roomGrain.RoomId);
    }

    /// <summary>
    /// Tells registered listeners an avatar left the tile (<paramref name="fromX"/>,
    /// <paramref name="fromY"/>) for where it stands now. Nothing is published when it did not
    /// change tile, so a caller may ask after every position update.
    /// </summary>
    public Task PublishMovedAsync(IRoomAvatar avatar, int fromX, int fromY, CancellationToken ct)
    {
        if (!EventModule.HasRegisteredListeners || (avatar.X == fromX && avatar.Y == fromY))
            return Task.CompletedTask;

        return EventModule.PublishToRegisteredAsync(
            new AvatarMovedEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = CausedByAvatar(avatar),
                ObjectId = avatar.ObjectId,
                FromX = fromX,
                FromY = fromY,
                ToX = avatar.X,
                ToY = avatar.Y,
            },
            ct
        );
    }

    private ActionContext CausedByAvatar(IRoomAvatar avatar) =>
        avatar is IRoomPlayer player
            ? ActionContext.CreateForPlayer(player.PlayerId, _roomGrain.RoomId)
            : ActionContext.CreateForSystem(_roomGrain.RoomId);

    public Task SetHandItemAsync(IRoomAvatar avatar, int handItemId, CancellationToken ct)
    {
        if (!avatar.SetHandItem(handItemId))
            return Task.CompletedTask;

        if (handItemId > 0)
            TimerSystem.Schedule(avatar.ObjectId, RoomConfig.HandItemExpireMs, _ =>
                SetHandItemAsync(avatar, 0, CancellationToken.None)
            );
        else
            TimerSystem.Cancel(avatar.ObjectId);

        return _roomGrain.SendComposerToRoomAsync(
            new CarryObjectMessageComposer { UserId = avatar.ObjectId, ItemType = handItemId },
            ct
        );
    }

    /// <summary>
    /// The avatar takes one sip (or bite) of what it carries, which the client otherwise plays by
    /// itself every ten seconds. False when it carries nothing, or a thing it can only hold.
    /// </summary>
    public async Task<bool> UseHandItemAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        if (!HandItems.IsConsumable(avatar.HandItemId))
            return false;

        avatar.HandItemUseEndsAtMs = NowMs() + (long)HandItems.USE_DURATION.TotalMilliseconds;

        // Five seconds after an item is taken the client's own loop undoes a use it is sent;
        // carrying the item anew starts those five seconds over.
        await _roomGrain.SendComposerToRoomAsync(
            new CarryObjectMessageComposer
            {
                UserId = avatar.ObjectId,
                ItemType = avatar.HandItemId,
            },
            ct
        );
        await _roomGrain.SendComposerToRoomAsync(
            new UseObjectMessageComposer { UserId = avatar.ObjectId, ItemType = avatar.HandItemId },
            ct
        );

        return true;
    }

    internal Task EndHandItemUseAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        avatar.HandItemUseEndsAtMs = 0;

        return _roomGrain.SendComposerToRoomAsync(
            new UseObjectMessageComposer { UserId = avatar.ObjectId, ItemType = 0 },
            ct
        );
    }

    public async Task<bool> PassHandItemAsync(
        ActionContext ctx,
        PlayerId targetId,
        CancellationToken ct
    )
    {
        if (
            targetId <= 0
            || targetId == ctx.PlayerId
            || !TryGetPlayer(ctx.PlayerId, out var giver)
            || !TryGetPlayer(targetId, out var receiver)
        )
            return false;

        var handItemId = giver.HandItemId;

        // Passing needs the two avatars side by side, as the client only offers it then.
        if (handItemId <= 0 || !AreAdjacent(giver, receiver))
            return false;

        // A switched-on Handitem blocker takes the offer away from every client in the room.
        if (FurnitureConfigurationControlLogic.IsOnInRoom<FurnitureHanditemBlockLogic>(FurniModule))
            return false;

        await SetHandItemAsync(giver, 0, ct);
        await SetHandItemAsync(receiver, handItemId, ct);

        await GrainFactory.SendComposerToPlayerAsync(
            targetId,
            new HandItemReceivedMessageComposer
            {
                GiverPlayerId = ctx.PlayerId,
                HandItemType = handItemId,
            },
            ct
        );

        return true;
    }

    public async Task<bool> DropHandItemAsync(ActionContext ctx, CancellationToken ct)
    {
        if (!TryGetPlayer(ctx.PlayerId, out var avatar) || avatar.HandItemId <= 0)
            return false;

        await SetHandItemAsync(avatar, 0, ct);

        return true;
    }

    public Task<bool> SetAvatarPostureAsync(
        RoomObjectId objectId,
        AvatarPostureType postureType,
        CancellationToken ct
    )
    {
        if (objectId <= 0 || !TryGetAvatar(objectId, out var avatar))
            return Task.FromResult(false);

        // Flash hides sit and stand from a rider (OwnAvatarMenuView.as:181-185), and Habbo leaves
        // a sitter on a chair and a sleeper in a bed as they are: stand on a chair and sit on a
        // bed changed nothing (official client capture 2026-12-14, 1/1 each).
        if (PetModule.IsRiding(avatar) || IsHeldByFurni(avatar))
            return Task.FromResult(false);

        var before = PostureOf(avatar);

        switch (postureType)
        {
            case AvatarPostureType.Sit:
                avatar.Sit(true, RoomConfig.FloorSitHeight);
                break;
            case AvatarPostureType.Stand:
                avatar.Sit(false);
                break;
        }

        PublishPostureChanged(avatar, before);

        return Task.FromResult(true);
    }

    /// <summary>Whether the avatar stands, sits or lies, read from its status.</summary>
    internal static AvatarPostureType PostureOf(IRoomAvatar avatar) =>
        avatar.HasStatus(AvatarStatusType.Lay) ? AvatarPostureType.Lay
        : avatar.HasStatus(AvatarStatusType.Sit) ? AvatarPostureType.Sit
        : AvatarPostureType.Stand;

    /// <summary>
    /// Tells the room the avatar took another posture than <paramref name="before"/>, by whatever
    /// way: the sit and stand buttons, a chair or a bed, or the first step away from one. Habbo's
    /// User Performs Action fired Sit on sitting down on the floor or a chair, Lay on lying down
    /// in a bed and Stand whenever a sit or a lay ended, a move from one chair to the next being
    /// both, and nothing when the button asked for the posture already held (official client
    /// capture 2026-12-14, 1/1 each). A bot fired it the same way, walked onto a chair, into a bed
    /// and off them; a pet is left out: its sit, on command or of its own, its lay and its
    /// standing up after either fired nothing (same capture, 1/1 each).
    /// </summary>
    internal void PublishPostureChanged(IRoomAvatar avatar, AvatarPostureType before)
    {
        var now = PostureOf(avatar);

        if (now == before || avatar is IRoomPet)
            return;

        PublishAction(avatar, AvatarActionType.Posture, (int)now);
    }

    /// <summary>
    /// Tells the room what an avatar just did. Queued, so it never blocks the caller. The event
    /// names the avatar by room index, so a bot or a pet is reported the same way a player is;
    /// only a player has a player id to blame it on, and anything else is the room's own doing.
    /// </summary>
    private void PublishAction(IRoomAvatar avatar, AvatarActionType actionType, int value) =>
        _roomGrain
            .PublishRoomEventAsync(
                new AvatarPerformsActionEvent
                {
                    RoomId = _roomGrain.RoomId,
                    CausedBy = CausedByAvatar(avatar),
                    ObjectId = avatar.ObjectId,
                    ActionType = actionType,
                    Value = value,
                },
                CancellationToken.None
            )
            .LogAndForget(Logger, "publish an event in room {RoomId}", _roomGrain.RoomId);

    internal int GetNextObjectId()
    {
        var objectId = _nextObjectId += 1;

        return objectId;
    }
}
