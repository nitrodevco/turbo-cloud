using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Orleans.Streams;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Watching;

namespace Turbo.Players.Grains;

/// <summary>
/// Waiting in a full room's line (<c>docs/room-queue.md</c>). The pending entry names the room
/// (<see cref="RoomEntryState.Queued"/>), so whatever takes the player elsewhere tells it they
/// left. A spectator also takes the room's stream, as a watch does, and gets its packets as they
/// are, with no envelope: their client's room session is that room, drawn without an avatar.
/// They have no active room, so the room directory, their friends and every room handler see
/// them outside it, and the room counts them nowhere.
/// </summary>
internal sealed partial class PlayerPresenceGrain
{
    public async Task SpectateRoomAsync(RoomId roomId, CancellationToken ct)
    {
        if (!IsQueuedIn(roomId) || _state.Spectating?.RoomId == roomId)
            return;

        // Gone since the room said a place was free: they leave its line.
        if (_sessionObserver is null)
        {
            await LeaveRoomQueueAsync(ct);

            return;
        }

        // A plugin's watch of the same room would bring its packets twice.
        await EndWatchAsync(roomId, releaseHold: true);

        var spectated = new SpectatedRoom(roomId);

        // In place before the subscription, so the room's first publish finds it, and before the
        // room takes the place, so the walk in the room may tell next finds them watching.
        _state.Spectating = spectated;

        RoomWatchView? view;

        try
        {
            var stream = GetRoomStream(roomId);

            await PurgeStaleSubscriptionsAsync(stream, roomId);
            spectated.Subscription = await stream.SubscribeAsync(this);

            // Asked once the subscription is in place, so every publish after the ones the view
            // shows reaches the spectator; those that arrive meanwhile wait for it. The room takes
            // the place in the turn it takes the view.
            view = await _grainFactory.GetRoomGrain(roomId).StartSpectatingAsync(PlayerId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to start the watch of spectator {PlayerId} in room {RoomId}",
                _state.PlayerId,
                roomId
            );

            // The client closed its queue window on the press: it is told the room closed instead.
            await LetGoOfQueuedRoomAsync(roomId, ct);
            await LeaveQueuedRoomAsync(roomId, refused: false, ct);

            return;
        }

        // Ended while the view was on its way: nothing more of the room is for this session.
        if (!ReferenceEquals(_state.Spectating, spectated))
            return;

        // No place left to watch from (the room told them where they stand), or no longer in
        // its line: they wait blind, or not at all.
        if (view is null)
        {
            await EndSpectatingAsync();

            return;
        }

        foreach (var composer in view.Composers)
            Enqueue(composer);

        foreach (var item in spectated.Gate.Open(view.Sequence))
            EnqueueSpectated(item, spectated);

        StartOutgoingFlush();
    }

    public async Task EnterQueuedRoomAsync(RoomId roomId, PlayerId ownerId, CancellationToken ct)
    {
        if (
            _sessionObserver is not null
            && _state.Spectating?.RoomId == roomId
            && IsQueuedIn(roomId)
        )
        {
            await WalkInFromLineAsync(roomId, ownerId, ct);

            return;
        }

        // Asking for this room again since (their client dropped what it watched): the line
        // sends them in for the place, or their entry takes it.
        if (_state.PendingRoomId == roomId)
            return;

        // Moved on to another room, or none: the place goes to the next in the line.
        await LetGoOfQueuedRoomAsync(roomId, ct);
    }

    /// <summary>
    /// The spectator walks in where they stand: the room makes their avatar, if the place is
    /// still theirs, and only then are they in it, through the stream they watched it by, so
    /// nothing it publishes meanwhile is missed. A place gone by now leaves them as they are:
    /// the room that took it told them so.
    /// </summary>
    private async Task WalkInFromLineAsync(RoomId roomId, PlayerId ownerId, CancellationToken ct)
    {
        var playerSnapshot = await _grainFactory
            .GetPlayerGrain(_state.PlayerId)
            .GetSummaryAsync(ct);

        var walkedIn = await RoomTelemetry.MeasureAsync(RoomTelemetry.AVATAR, roomId, () =>
            _grainFactory
                .GetRoomGrain(roomId)
                .WalkInFromLineAsync(
                    ActionContext.CreateForPlayer(_state.PlayerId, roomId),
                    playerSnapshot,
                    ct
                )
        );

        if (walkedIn is not { } entryTail)
            return;

        // From here to the room being theirs nothing awaits, so the stream is never without a
        // room to bring its packets for.
        var stream = TakeSpectatedStream(roomId);

        await ClearPendingRoomAsync(ct);

        var visits = BeginActiveRoomAsync(roomId, ownerId, ct);

        _roomOutboundSub = stream ?? await SubscribeToRoomAsync(roomId);

        // YouAreNotSpectator, then their own avatar and the rest of an entry.
        await SendComposerAsync(entryTail, ct);
        await visits;

        RefreshBadgesRank();

        // Last, as for any entry (RoomService.EnterRoomAsync): the client takes a poll offer only
        // for the room session it has.
        try
        {
            await _grainFactory.GetPlayerRoomPollGrain(_state.PlayerId).OfferAsync(roomId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to offer the poll of room {RoomId} to player {PlayerId} walking in from its line",
                roomId,
                _state.PlayerId
            );
        }
    }

    public Task OnLeftRoomQueueAsync(RoomId roomId, bool refused, CancellationToken ct) =>
        LeaveQueuedRoomAsync(roomId, refused, ct);

    /// <summary>
    /// Ends the wait for <paramref name="roomId"/> on this side and tells the client: a refusal
    /// as the line's own error, which the client answers with Quit and the hotel view; anything
    /// else as the room closing. Nothing when the player waits for another room or none.
    /// </summary>
    private async Task LeaveQueuedRoomAsync(RoomId roomId, bool refused, CancellationToken ct)
    {
        if (!IsQueuedIn(roomId))
            return;

        await ClearPendingRoomAsync(ct);

        IComposer farewell = refused
            ? new CantConnectMessageComposer
            {
                ErrorType = RoomConnectionErrorType.EnterQueue,
                AdditionalInfo = RoomQueueCodes.GENERIC,
            }
            : new CloseConnectionMessageComposer();

        await SendComposerAsync(farewell, ct);
    }

    /// <summary>
    /// The session that waited in a room's line is gone or replaced: the room lets their place go
    /// to the next in it.
    /// </summary>
    private async Task LeaveRoomQueueAsync(CancellationToken ct)
    {
        if (_state.PendingRoomState != RoomEntryState.Queued || _state.PendingRoomId <= 0)
            return;

        var roomId = _state.PendingRoomId;

        await ClearPendingRoomAsync(ct);
        await LetGoOfQueuedRoomAsync(roomId, ct);
    }

    /// <summary>
    /// Tells the room the player no longer waits in its line, nor takes the place it held for
    /// them. A flow's own call: the room never awaits one.
    /// </summary>
    private async Task LetGoOfQueuedRoomAsync(RoomId roomId, CancellationToken ct)
    {
        try
        {
            await _grainFactory.GetRoomGrain(roomId).LeaveQueueAsync(_state.PlayerId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to take player {PlayerId} out of the line of room {RoomId}",
                _state.PlayerId,
                roomId
            );
        }
    }

    private bool IsQueuedIn(RoomId roomId) =>
        roomId > 0
        && _state.PendingRoomId == roomId
        && _state.PendingRoomState == RoomEntryState.Queued;

    /// <summary>
    /// A spectated room's publish: each composer the session may have, as the room's players get
    /// it. The room's holds on its players' sends are for the players in it, which a spectator
    /// is not.
    /// </summary>
    private void EnqueueSpectated(RoomOutboundSnapshot item, SpectatedRoom spectated)
    {
        if (
            !spectated.Gate.Admit(item)
            || _sessionObserver is null
            || item.Composers.IsDefaultOrEmpty
            || (item.ExcludedPlayerIds is not null && item.ExcludedPlayerIds.Contains(PlayerId))
        )
            return;

        RoomTelemetry.RecordStreamDelivery(item.PublishedAtUtcTicks);

        foreach (var composer in item.Composers)
            Enqueue(composer);
    }

    /// <summary>
    /// The stream the player watched <paramref name="roomId"/> through, taken over by their entry
    /// into it: they get its packets as anyone in it does from now on, with nothing missed in
    /// between. Null when they did not watch it.
    /// </summary>
    private StreamSubscriptionHandle<RoomOutboundSnapshot>? TakeSpectatedStream(RoomId roomId)
    {
        if (_state.Spectating is not { } spectated || spectated.RoomId != roomId)
            return null;

        _state.Spectating = null;

        return spectated.Subscription;
    }

    /// <summary>Ends the player's watch from a room's line: its stream first, so nothing more of it arrives.</summary>
    private async Task EndSpectatingAsync()
    {
        if (_state.Spectating is not { } spectated)
            return;

        _state.Spectating = null;

        if (spectated.Subscription is not { } subscription)
            return;

        try
        {
            await subscription.UnsubscribeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to unsubscribe spectator {PlayerId} from room {RoomId}",
                _state.PlayerId,
                spectated.RoomId
            );
        }
    }
}
