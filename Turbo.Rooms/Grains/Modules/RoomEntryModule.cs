using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Navigator;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Onboarding;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Rooms.Grains.Modules;

/// <summary>
/// Decides whether a player may enter the room (bans, capacity, door mode) and owns the doorbell
/// queue: players waiting outside a locked door until someone with rights answers. The line of
/// a full room is <see cref="RoomQueueModule"/>'s.
/// </summary>
public sealed class RoomEntryModule(
    RoomGrain roomGrain,
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IPlayerOnboardingService? onboarding
) : RoomGrainComponent(roomGrain)
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory = dbCtxFactory;

    /// <param name="ignoreCapacity">
    /// For a player of the room's line whose turn came: everything but the room being full is
    /// asked (<see cref="RoomQueueModule.AdmitAsync"/>).
    /// </param>
    public async Task<RoomEntryAccessType> CheckAccessAsync(
        PlayerId playerId,
        string? password,
        bool bypassDoor,
        bool ignoreCapacity = false
    )
    {
        if (State.IsDeleting)
            return RoomEntryAccessType.Closed;

        var controllerLevel = await SecurityModule.GetControllerLevelAsync(playerId);
        var snapshot = State.RoomSnapshot;

        // A player with an avatar here is reloading the room they are already standing in. They
        // already hold a slot and are already past the door, so counting them against capacity or
        // sending them back to the doorbell would eject them from a room they legitimately
        // occupy. Bans still apply, so a ban placed while they are inside takes effect.
        var isReentering = State.AvatarsByPlayerId.ContainsKey(playerId);

        // The line kept a place for them: the door was asked again when their turn came, so the
        // place lets them past the full room and the door alike. Bans still apply.
        var hasHeldPlace = QueueModule.HasHeldPlace(playerId);

        if (controllerLevel < RoomControllerType.Owner)
        {
            if (GetIsBanned(playerId))
                return RoomEntryAccessType.Banned;

            // A room hidden over a lapsed Builders Club membership is the owner's alone until
            // they renew it or give the borrowed furni back. Re-entering does not excuse it:
            // whoever is inside when it is hidden stays, but nobody comes back in.
            if (
                snapshot.HiddenByBc
                && !await SecurityModule.HasPermissionAsync(
                    playerId,
                    PermissionNodes.Room.ENTER_HIDDEN
                )
            )
                return RoomEntryAccessType.HiddenByBuildersClub;

            // Counted here, not asked of the room directory: the singleton only knows this
            // room's head count because this room's players told it. The places the line holds
            // count as taken. Full, a player the door would let in may wait in the line; one it
            // would not is turned away as before, without being asked the door.
            if (
                !ignoreCapacity
                && !isReentering
                && !hasHeldPlace
                && QueueModule.IsFull()
                && !await SecurityModule.HasPermissionAsync(
                    playerId,
                    PermissionNodes.Room.ENTER_FULL
                )
            )
                return
                    RoomConfig.QueueEnabled
                    && await CheckDoorAsync(playerId, controllerLevel, password, bypassDoor)
                        == RoomEntryAccessType.Allowed
                    ? RoomEntryAccessType.Queue
                    : RoomEntryAccessType.Full;
        }

        if (isReentering || hasHeldPlace)
            return RoomEntryAccessType.Allowed;

        return await CheckDoorAsync(playerId, controllerLevel, password, bypassDoor);
    }

    /// <summary>Whether the door lets the player through: past it, the doorbell, the password, ...</summary>
    private async Task<RoomEntryAccessType> CheckDoorAsync(
        PlayerId playerId,
        RoomControllerType controllerLevel,
        string? password,
        bool bypassDoor
    )
    {
        if (
            bypassDoor
            || controllerLevel >= RoomControllerType.Rights
            || await SecurityModule.HasPermissionAsync(playerId, PermissionNodes.Room.ENTER_LOCKED)
        )
            return RoomEntryAccessType.Allowed;

        var snapshot = State.RoomSnapshot;

        return snapshot.DoorMode switch
        {
            RoomDoorModeType.Locked => RoomEntryAccessType.Doorbell,
            RoomDoorModeType.Password => CheckPassword(snapshot.Password, password),
            RoomDoorModeType.NoobLobby => await IsNewUserAsync(playerId)
                ? RoomEntryAccessType.Allowed
                : RoomEntryAccessType.NewUsersOnly,
            RoomDoorModeType.FriendsOnly => await IsFriendOfOwnerAsync(playerId)
                ? RoomEntryAccessType.Allowed
                : RoomEntryAccessType.FriendsOnly,
            _ => RoomEntryAccessType.Allowed,
        };
    }

    // The owner's messenger answers from memory and interleaved, and awaits nothing of a room.
    private Task<bool> IsFriendOfOwnerAsync(PlayerId playerId) =>
        GrainFactory
            .GetPlayerMessengerGrain(State.RoomSnapshot.OwnerId)
            .IsFriendAsync(playerId, CancellationToken.None);

    private async Task<bool> IsNewUserAsync(PlayerId playerId) =>
        onboarding is not null
        && await onboarding.GetNoobnessLevelAsync(playerId, CancellationToken.None)
            == NoobnessLevelType.RealNoob;

    /// <summary>
    /// Registers the player at the door and notifies every controller currently in the room.
    /// Returns false when nobody is present to answer, in which case the player is not queued.
    /// </summary>
    public async Task<bool> RingDoorbellAsync(
        PlayerId playerId,
        string playerName,
        CancellationToken ct
    )
    {
        RemoveDoorbellRinger(playerId);

        var controllerIds = await GetPresentControllerIdsAsync();

        if (controllerIds.Count == 0)
            return false;

        State.DoorbellRingersByName[playerName] = playerId;

        await GrainFactory.SendComposerToPlayersAsync(
            controllerIds,
            new DoorbellMessageComposer { Username = playerName },
            ct
        );

        return true;
    }

    /// <summary>
    /// Resolves a doorbell answer from a controller. Returns the waiting player's id, or null when
    /// the answerer lacks rights or nobody by that name is waiting. Other controllers are told the
    /// outcome so their doorbell prompt closes.
    /// </summary>
    public async Task<PlayerId?> AnswerDoorbellAsync(
        ActionContext ctx,
        string playerName,
        bool accepted,
        CancellationToken ct
    )
    {
        var controllerLevel = await SecurityModule.GetControllerLevelAsync(ctx);

        if (controllerLevel < RoomControllerType.Rights)
            return null;

        if (!State.DoorbellRingersByName.Remove(playerName, out var ringerId))
            return null;

        var controllerIds = await GetPresentControllerIdsAsync();

        IComposer composer = accepted
            ? new FlatAccessibleMessageComposer
            {
                RoomId = _roomGrain.RoomId,
                Username = playerName,
            }
            : new FlatAccessDeniedMessageComposer
            {
                RoomId = _roomGrain.RoomId,
                Username = playerName,
            };

        await GrainFactory.SendComposerToPlayersAsync(controllerIds, composer, ct);

        return ringerId;
    }

    public void RemoveDoorbellRinger(PlayerId playerId)
    {
        var ringers = State.DoorbellRingersByName;

        foreach (var name in ringers.Where(x => x.Value == playerId).Select(x => x.Key).ToList())
            ringers.Remove(name);
    }

    public bool GetIsBanned(PlayerId playerId)
    {
        if (!State.BannedUntilByPlayerId.TryGetValue(playerId, out var bannedUntil))
            return false;

        if (bannedUntil > UtcNow.UtcDateTime)
            return true;

        State.BannedUntilByPlayerId.Remove(playerId);

        return false;
    }

    internal async Task EnsureBansLoadedAsync(CancellationToken ct)
    {
        if (State.IsBansLoaded)
            return;

        var now = UtcNow.UtcDateTime;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entities = await dbCtx
            .RoomBans.AsNoTracking()
            .Where(x => x.RoomEntityId == _roomGrain.RoomId.Value && x.DateExpires > now)
            .ToListAsync(ct);

        foreach (var entity in entities)
            State.BannedUntilByPlayerId[PlayerId.Parse(entity.PlayerEntityId)] = entity.DateExpires;

        State.IsBansLoaded = true;
    }

    private static RoomEntryAccessType CheckPassword(string expected, string? provided)
    {
        if (string.IsNullOrEmpty(expected))
            return RoomEntryAccessType.Allowed;

        if (string.IsNullOrEmpty(provided))
            return RoomEntryAccessType.PasswordRequired;

        return string.Equals(expected, provided, StringComparison.Ordinal)
            ? RoomEntryAccessType.Allowed
            : RoomEntryAccessType.InvalidPassword;
    }

    /// <summary>
    /// Who in the room may answer the door. The levels are asked side by side: in a group
    /// homeroom each one not known yet is a question to the group.
    /// </summary>
    private async Task<List<PlayerId>> GetPresentControllerIdsAsync()
    {
        var playerIds = State.AvatarsByPlayerId.Keys.ToList();
        var levels = await Task.WhenAll(
            playerIds.Select(x => SecurityModule.GetControllerLevelAsync(x))
        );
        var result = new List<PlayerId>();

        for (var i = 0; i < playerIds.Count; i++)
        {
            if (levels[i] >= RoomControllerType.Rights)
                result.Add(playerIds[i]);
        }

        return result;
    }
}
