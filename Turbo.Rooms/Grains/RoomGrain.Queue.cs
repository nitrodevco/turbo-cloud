using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Rooms.Grains;

public sealed partial class RoomGrain
{
    public async Task<bool> JoinQueueAsync(
        PlayerId playerId,
        string? password,
        RoomEntrySnapshot arrival,
        CancellationToken ct
    )
    {
        try
        {
            return await QueueModule.JoinAsync(playerId, password, arrival, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to put player {PlayerId} in the line of room {RoomId}",
                playerId,
                _state.RoomId
            );

            throw;
        }
    }

    public Task<bool> ChangeQueueAsync(
        PlayerId playerId,
        RoomQueueTargetType target,
        CancellationToken ct
    ) => Task.FromResult(QueueModule.Change(playerId, target));

    public async Task LeaveQueueAsync(PlayerId playerId, CancellationToken ct)
    {
        try
        {
            await QueueModule.LeaveAsync(playerId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to take player {PlayerId} out of the line of room {RoomId}",
                playerId,
                _state.RoomId
            );
        }
    }

    public Task HoldPlaceForReentryAsync(PlayerId playerId, CancellationToken ct)
    {
        QueueModule.HoldForReentry(playerId);

        return Task.CompletedTask;
    }

    /// <summary>
    /// A spectator walking in from the line: the held place is asked for in the same turn the
    /// avatar is made in, so a ban, the room closing or the place running out between the room
    /// telling their presence and the presence coming back leaves them out. They arrive the way
    /// they came to the door. Not through <c>IRoomService</c>, which raises
    /// <see cref="RoomEnteredEvent"/> for every other entry: this one raises it here, once. The
    /// client leaves the spectator view first (<c>RoomMessageHandler.onYouAreNotSpectator</c>: the
    /// frame and the queue window go, the me menu and the chat input come), then is given its
    /// avatar as any entry gives it.
    /// </summary>
    public async Task<ImmutableArray<IComposer>?> WalkInFromLineAsync(
        ActionContext ctx,
        PlayerSummarySnapshot snapshot,
        CancellationToken ct
    )
    {
        var playerId = snapshot.PlayerId;

        if (_state.IsDeleting || !QueueModule.WalksInFromSpectating(playerId, out var arrival))
            return null;

        ImmutableArray<IComposer> tail;

        try
        {
            tail = await EnterAsync(ctx, snapshot, arrival, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to let spectator {PlayerId} walk into room {RoomId}",
                playerId,
                _state.RoomId
            );

            // Nothing of the walk in is left: no avatar, no place, and they are told the room
            // closed rather than left watching it.
            await AvatarModule.RemoveAvatarFromPlayerAsync(ctx, playerId, ct);
            await QueueModule.SendAwayAsync(playerId, ct);

            return null;
        }

        _eventSystem.PublishCommitted(
            new RoomEnteredEvent { PlayerId = playerId, RoomId = _state.RoomId }
        );

        return [new YouAreNotSpectatorMessageComposer { RoomId = _state.RoomId }, .. tail];
    }
}
