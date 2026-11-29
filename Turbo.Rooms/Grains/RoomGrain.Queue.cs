using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Rooms.Grains;

public sealed partial class RoomGrain
{
    public async Task<bool> JoinQueueAsync(
        PlayerId playerId,
        string? password,
        bool bypassDoor,
        CancellationToken ct
    )
    {
        try
        {
            return await QueueModule.JoinAsync(playerId, password, bypassDoor, ct);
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

    public async Task<bool> ChangeQueueAsync(
        PlayerId playerId,
        RoomQueueTargetType target,
        CancellationToken ct
    )
    {
        try
        {
            return await QueueModule.ChangeAsync(playerId, target, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to change how player {PlayerId} waits in the line of room {RoomId} to {Target}",
                playerId,
                _state.RoomId,
                target
            );

            return false;
        }
    }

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
}
