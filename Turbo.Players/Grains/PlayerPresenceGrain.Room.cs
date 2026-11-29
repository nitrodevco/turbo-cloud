using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Orleans;
using Orleans.Runtime;
using Orleans.Streams;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Messages.Outgoing.Room.Permissions;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Quests.Enums;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Players.Grains;

internal sealed partial class PlayerPresenceGrain
{
    public Task<RoomPointerSnapshot> GetActiveRoomAsync(CancellationToken ct) =>
        Task.FromResult(
            new RoomPointerSnapshot
            {
                RoomId = _state.ActiveRoomId,
                ActiveSinceUtc = _state.ActiveRoomSinceUtc,
            }
        );

    public Task<RoomPendingSnapshot> GetPendingRoomAsync(CancellationToken ct) =>
        Task.FromResult(
            new RoomPendingSnapshot
            {
                RoomId = _state.PendingRoomId,
                State = _state.PendingRoomState,
            }
        );

    public Task ForwardToRoomAsync(RoomId roomId, RoomEntrySnapshot entry, CancellationToken ct)
    {
        // Recorded before the forward is queued, in the same turn, so the entry is in place by
        // the time the client asks to come in.
        _state.PendingEntryRoomId = roomId;
        _state.PendingEntry = entry;
        _state.PendingEntrySetAtUtc = DateTime.UtcNow;

        return SendComposerAsync(new RoomForwardMessageComposer { RoomId = roomId }, ct);
    }

    public Task<RoomEntrySnapshot> GetPendingRoomEntryAsync(RoomId roomId, CancellationToken ct) =>
        Task.FromResult(PendingEntryFor(roomId));

    /// <summary>
    /// The entry a forward named for <paramref name="roomId"/>, while it is fresh; a plain
    /// entry otherwise.
    /// </summary>
    private RoomEntrySnapshot PendingEntryFor(RoomId roomId) =>
        _state.PendingEntryRoomId == roomId
        && DateTime.UtcNow - _state.PendingEntrySetAtUtc
            <= TimeSpan.FromMilliseconds(_playerConfig.PendingRoomEntryTtlMs)
            ? _state.PendingEntry
            : RoomEntrySnapshot.Default;

    public async Task SetActiveRoomAsync(RoomId roomId, PlayerId ownerId, CancellationToken ct)
    {
        if (roomId <= 0)
            return;

        await ClearActiveRoomAsync(ct);

        // Ends a watch from a room's line too: an entry this way is a new room session of the
        // client's, whatever it watched before (a spectator's walk in keeps its stream:
        // WalkInFromLineAsync).
        await ClearPendingRoomAsync(ct);

        // A room the player watched they now get as anyone in it does, not twice.
        await EndWatchAsync(roomId, releaseHold: true);

        // Admission has succeeded. The distinct visit, the directory, the room stream and the
        // player's summary do not depend on each other, so they are asked together; all of them
        // are in place before the room makes the avatar. The owner comes from the room that
        // admitted the player, so an entry never reads the room back from the database.
        var visits = BeginActiveRoomAsync(roomId, ownerId, ct);
        var subscribe = SubscribeToRoomAsync(roomId);
        var summary = RoomTelemetry.MeasureAsync(RoomTelemetry.PLAYER_SUMMARY, roomId, () =>
            _grainFactory.GetPlayerGrain(_state.PlayerId).GetSummaryAsync(ct)
        );

        await Task.WhenAll(visits, subscribe, summary);

        _roomOutboundSub = await subscribe;
        var playerSnapshot = await summary;

        // Only the room a furni named gets the entry it named; anywhere else is a plain walk in.
        var entry = PendingEntryFor(roomId);

        _state.PendingEntryRoomId = -1;
        _state.PendingEntry = RoomEntrySnapshot.Default;

        var entryTail = await RoomTelemetry.MeasureAsync(RoomTelemetry.AVATAR, roomId, () =>
            _grainFactory
                .GetRoomGrain(roomId)
                .CreateAvatarFromPlayerAsync(
                    ActionContext.CreateForPlayer(_state.PlayerId, roomId),
                    playerSnapshot,
                    entry,
                    ct
                )
        );

        // Queued the moment the room answers, ahead of anything the room stream brings next
        // (the avatar's first UserUpdate among it), so the entry ends in Habbo's order.
        await SendComposerAsync(entryTail, ct);

        RefreshBadgesRank();
    }

    /// <summary>
    /// The player is in <paramref name="roomId"/> from now on: the session is told with its next
    /// flush, and the room's directory, the navigator's history and the distinct visit to another
    /// player's room are recorded. Returns what is awaited of that (the directory, the visit).
    /// </summary>
    private Task BeginActiveRoomAsync(RoomId roomId, PlayerId ownerId, CancellationToken ct)
    {
        var visit =
            ownerId > 0 && ownerId != _state.PlayerId
                ? RecordRoomVisitAsync(roomId, ct)
                : Task.CompletedTask;

        _state.ActiveRoomId = roomId;
        _state.ActiveRoomSinceUtc = DateTime.UtcNow;
        OnActiveRoomChanged();

        var directory = _grainFactory
            .GetRoomDirectoryGrain()
            .AddPlayerToRoomAsync(_state.PlayerId, roomId, ct);

        _grainFactory
            .GetPlayerNavigatorGrain(_state.PlayerId)
            .RecordRoomVisitAsync(roomId, CancellationToken.None)
            .LogAndForget(
                _logger,
                "record visit of player {PlayerId} to room {RoomId}",
                _state.PlayerId,
                roomId
            );

        return Task.WhenAll(visit, directory);
    }

    /// <summary>The room's stream, subscribed once any this activation did not make are let go.</summary>
    private Task<StreamSubscriptionHandle<RoomOutboundSnapshot>> SubscribeToRoomAsync(
        RoomId roomId
    ) => RoomTelemetry.MeasureAsync(RoomTelemetry.SUBSCRIBE, roomId, async () =>
        {
            var stream = GetRoomStream(roomId);

            await PurgeStaleSubscriptionsAsync(stream, roomId);

            return await stream.SubscribeAsync(this);
        });

    /// <summary>
    /// A rank moves when other players get badges too, so entering a room is when it is looked
    /// at again. Told, not awaited: the presence never awaits the badge grain. A rank that did
    /// change comes back as OnBadgesRankChangedAsync, now that the avatar exists.
    /// </summary>
    private void RefreshBadgesRank() =>
        _grainFactory
            .GetPlayerBadgeGrain(_state.PlayerId)
            .RefreshBadgesRankAsync(CancellationToken.None)
            .LogAndForget(_logger, "refresh the badges rank of player {PlayerId}", _state.PlayerId);

    /// <summary>
    /// Persists the distinct visit to another player's room. A failed write is logged and never
    /// costs the player the room they were admitted to.
    /// </summary>
    private async Task RecordRoomVisitAsync(RoomId roomId, CancellationToken ct)
    {
        var value = roomId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        try
        {
            await using var db = await _achievementDatabase.CreateDbContextAsync(ct);
            _achievementFacts.Record(
                db,
                _state.PlayerId,
                new()
                {
                    Source = AchievementSources.VISIT,
                    OperationId = Guid.NewGuid().ToString("N"),
                    OccurredAtUtc = DateTime.UtcNow,
                    Value = value,
                }
            );
            await db.SaveChangesAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to persist the visit of player {PlayerId} to room {RoomId}",
                _state.PlayerId,
                roomId
            );
            return;
        }

        _grainFactory
            .GetPlayerDailyTaskGrain(_state.PlayerId)
            .RecordActivityAsync(DailyTaskActivity.RoomVisit, value, CancellationToken.None)
            .LogAndForget(
                _logger,
                "count the visit of player {PlayerId} to room {RoomId} for daily tasks",
                _state.PlayerId,
                roomId
            );
    }

    /// <summary>
    /// Leaves the current room. The stream subscription is released first and every step is
    /// isolated, so a failing room or directory call can never leave the subscription behind
    /// for a later activation to receive items it has no observer for.
    /// </summary>
    public async Task ClearActiveRoomAsync(CancellationToken ct)
    {
        var prev = await LeaveActiveRoomAsync(ct);

        if (prev <= 0)
            return;

        var ctx = ActionContext.CreateForPlayer(_state.PlayerId, prev);

        try
        {
            await _grainFactory
                .GetRoomGrain(prev)
                .RemoveAvatarFromPlayerAsync(ctx, ctx.PlayerId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to remove avatar for player {PlayerId} from room {RoomId}",
                _state.PlayerId,
                prev
            );
        }
    }

    /// <summary>
    /// The room already dropped this player's avatar (kick, ban, room deletion, wired kick) and
    /// the session only has to follow. Unlike <see cref="ClearActiveRoomAsync"/> this never calls
    /// the room grain, so a room grain may invoke it without deadlocking on itself.
    /// </summary>
    public async Task OnRemovedFromRoomAsync(RoomId roomId, bool kicked, CancellationToken ct)
    {
        if (_state.ActiveRoomId != roomId)
            return;

        await LeaveActiveRoomAsync(ct);

        IReadOnlyList<IComposer> composers = kicked
            ?
            [
                new GenericErrorMessage { ErrorCode = RoomGenericErrorType.RoomKicked },
                new CloseConnectionMessageComposer(),
            ]
            : [new CloseConnectionMessageComposer()];

        await SendComposerAsync(composers, ct);
    }

    /// <summary>
    /// Forgets the active room: releases the stream, clears the pointer and leaves the room
    /// directory. Returns the room that was left, or -1 when there was none.
    /// </summary>
    private async Task<RoomId> LeaveActiveRoomAsync(CancellationToken ct)
    {
        await UnsubscribeFromRoomStreamAsync();
        ReleaseAllHolds();

        if (_state.ActiveRoomId <= 0)
            return -1;

        var prev = _state.ActiveRoomId;

        _state.ActiveRoomId = -1;
        _state.ActiveRoomSinceUtc = DateTime.UtcNow;
        OnActiveRoomChanged();

        try
        {
            await _grainFactory
                .GetRoomDirectoryGrain()
                .RemovePlayerFromRoomAsync(_state.PlayerId, prev, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to remove player {PlayerId} from room directory for room {RoomId}",
                _state.PlayerId,
                prev
            );
        }

        return prev;
    }

    /// <summary>
    /// Whatever the player waited for before, they watch no room's line now: a client asking
    /// for a room again has dropped the room session it watched in.
    /// </summary>
    public async Task SetPendingRoomAsync(RoomId roomId, RoomEntryState state, CancellationToken ct)
    {
        await EndSpectatingAsync();

        _state.PendingRoomId = roomId;
        _state.PendingRoomState = state;
    }

    /// <summary>Ends the pending entry, and with it a watch from a room's line.</summary>
    public async Task ClearPendingRoomAsync(CancellationToken ct)
    {
        await EndSpectatingAsync();

        _state.PendingRoomId = -1;
        _state.PendingRoomState = RoomEntryState.None;
    }

    public async Task OnControllerLevelUpdatedAsync(
        RoomId roomId,
        RoomControllerType controllerType,
        CancellationToken ct
    )
    {
        if (_state.ActiveRoomId != roomId)
            return;

        if (controllerType >= RoomControllerType.Rights)
        {
            await SendComposerAsync(
                new YouAreControllerMessageComposer
                {
                    RoomId = roomId,
                    ControllerLevel = controllerType,
                },
                ct
            );

            if (controllerType >= RoomControllerType.Owner)
                await SendComposerAsync(new YouAreOwnerMessageComposer { RoomId = roomId }, ct);
        }
        else
        {
            await SendComposerAsync(new YouAreNotControllerMessageComposer { RoomId = roomId }, ct);
        }
    }

    private IAsyncStream<RoomOutboundSnapshot> GetRoomStream(RoomId roomId)
    {
        var provider = this.GetStreamProvider(OrleansStreamProviders.ROOM_STREAM_PROVIDER);
        var streamId = StreamId.Create(OrleansStreamNames.ROOM_STREAM, roomId.Value);

        return provider.GetStream<RoomOutboundSnapshot>(streamId);
    }

    private async Task UnsubscribeFromRoomStreamAsync()
    {
        var subscription = _roomOutboundSub;

        if (subscription is null)
            return;

        _roomOutboundSub = null;

        try
        {
            await subscription.UnsubscribeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to unsubscribe player {PlayerId} from room stream {RoomId}",
                _state.PlayerId,
                _state.ActiveRoomId
            );
        }
    }

    /// <summary>
    /// Explicit stream subscriptions outlive the activation that created them. If an earlier
    /// activation of this grain died without unsubscribing, the pub-sub still routes the room's
    /// items here and Orleans drops them with "no subscriber for that stream". Clear those before
    /// subscribing again so the only subscription is the one this activation observes.
    /// </summary>
    private async Task PurgeStaleSubscriptionsAsync(
        IAsyncStream<RoomOutboundSnapshot> stream,
        RoomId roomId
    )
    {
        try
        {
            var handles = await stream.GetAllSubscriptionHandles();

            if (handles.Count == 0)
                return;

            _logger.LogWarning(
                "Purging {Count} stale room stream subscription(s) for player {PlayerId} in room {RoomId}",
                handles.Count,
                _state.PlayerId,
                roomId
            );

            foreach (var handle in handles)
                await handle.UnsubscribeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to purge stale room stream subscriptions for player {PlayerId} in room {RoomId}",
                _state.PlayerId,
                roomId
            );
        }
    }
}
