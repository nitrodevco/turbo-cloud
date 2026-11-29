using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Context;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Configuration;

namespace Turbo.Rooms.Grains;

/// <summary>
/// Finds where a hopper sends a player, one grain for the hotel. It reads and keeps nothing:
/// no state, nothing to flush, so an idle one may go. The query is here and not in the room
/// because a room must not wait on a query: the hopper tells this grain and goes on, and the
/// answer is told back to it (<see cref="HopperDestinationInteraction"/>).
/// </summary>
internal sealed class HopperDestinationGrain : Grain, IHopperDestinationGrain
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly RoomConfig _roomConfig;
    private readonly IGrainFactory _grainFactory;
    private readonly TimeProvider _time;
    private readonly ILogger<IHopperDestinationGrain> _logger;

    public HopperDestinationGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<RoomConfig> roomConfig,
        IGrainFactory grainFactory,
        TimeProvider time,
        ILogger<IHopperDestinationGrain> logger
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _roomConfig = roomConfig.Value;
        _grainFactory = grainFactory;
        _time = time;
        _logger = logger;
    }

    public async Task FindDestinationAsync(
        int definitionId,
        RoomId fromRoomId,
        RoomObjectId hopperId,
        PlayerId playerId,
        CancellationToken ct
    )
    {
        (RoomId RoomId, int ItemId)? destination = null;

        try
        {
            destination = await PickAsync(definitionId, fromRoomId, playerId, ct);
        }
        catch (Exception ex)
        {
            // Answered all the same, with no room: the hopper lets them out now rather than
            // when it stops waiting.
            _logger.LogError(
                ex,
                "Failed to find where hopper {ItemId} in room {RoomId} sends player {PlayerId}",
                hopperId,
                fromRoomId,
                playerId
            );
        }

        // Told, not awaited: the room answers in its own turn.
        _grainFactory
            .GetRoomGrain(fromRoomId)
            .InteractWithItemRemotelyAsync(
                hopperId,
                new HopperDestinationInteraction
                {
                    PlayerId = playerId,
                    RoomId = destination?.RoomId,
                    ItemId = destination?.ItemId ?? 0,
                },
                CancellationToken.None
            )
            .LogAndForget(
                _logger,
                "tell hopper {ItemId} in room {RoomId} where it sends player {PlayerId}",
                hopperId,
                fromRoomId,
                playerId
            );
    }

    /// <summary>
    /// A random other room where a hopper of this kind stands and whose door would let the
    /// player in, and a hopper of this kind there; null when there is none. At most
    /// <see cref="RoomConfig.HopperDestinationCandidates"/> hoppers are weighed, read from a
    /// random place in the list, so each one stays in reach without all being read.
    /// </summary>
    private async Task<(RoomId RoomId, int ItemId)?> PickAsync(
        int definitionId,
        RoomId fromRoomId,
        PlayerId playerId,
        CancellationToken ct
    )
    {
        var now = _time.GetUtcNow().UtcDateTime;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        // Rooms open to everyone (no doorbell, password or invite list), not hidden by the
        // Builders Club, and that have not banned the player.
        var standing = dbCtx
            .Furnitures.AsNoTracking()
            .Where(x =>
                x.FurnitureDefinitionEntityId == definitionId
                && x.RoomEntityId != null
                && x.RoomEntityId != fromRoomId.Value
                && x.RoomEntity!.DoorMode == RoomDoorModeType.Open
                && !x.RoomEntity.HiddenByBc
                && !dbCtx.RoomBans.Any(ban =>
                    ban.RoomEntityId == x.RoomEntityId
                    && ban.PlayerEntityId == playerId.Value
                    && ban.DateExpires > now
                )
            );

        var count = await standing.CountAsync(ct);

        if (count == 0)
            return null;

        var limit = Math.Max(1, _roomConfig.HopperDestinationCandidates);
        var skip = count > limit ? Random.Shared.Next(count - limit + 1) : 0;

        var candidates = await standing
            .OrderBy(x => x.Id)
            .Skip(skip)
            .Take(limit)
            .Select(x => new
            {
                ItemId = x.Id,
                RoomId = x.RoomEntityId!.Value,
                x.RoomEntity!.PlayersMax,
            })
            .ToListAsync(ct);

        var rooms = candidates.GroupBy(x => RoomId.Parse(x.RoomId)).ToList();

        // Not full: what the directory counts in each, against what the room takes (0: no
        // limit). A room that is not loaded has nobody in it.
        var populations = await _grainFactory
            .GetRoomDirectoryGrain()
            .GetRoomPopulationsAsync([.. rooms.Select(room => room.Key)], ct);

        var open = rooms
            .Where(room =>
                room.First().PlayersMax <= 0
                || populations.GetValueOrDefault(room.Key) < room.First().PlayersMax
            )
            .ToList();

        if (open.Count == 0)
            return null;

        var room = open[Random.Shared.Next(open.Count)];
        var hoppers = room.ToList();

        return (room.Key, hoppers[Random.Shared.Next(hoppers.Count)].ItemId);
    }
}
