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

    // Where the rooms read start and which room and hopper are picked; a test gives one of its own.
    private readonly Random _random;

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
        _random = Random.Shared;
    }

    public async Task FindDestinationAsync(
        int definitionId,
        RoomId fromRoomId,
        RoomObjectId hopperId,
        PlayerId playerId,
        int searchId,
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
                    SearchId = searchId,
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
    /// player in, and a hopper of this kind there; null when there is none. The rooms are read
    /// <see cref="RoomConfig.HopperDestinationCandidates"/> at a time, in id order from a random
    /// one and round past the last to the first, so every room is as likely to be among the
    /// first read as any other; a room is picked from the first rooms read that are not full,
    /// and reading goes on while every room read was full, until each has been read once.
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

        // The rooms a hopper of this kind stands in, the hotel's own furni or lent by the
        // Builders Club, that are open to everyone (no doorbell, password or invite list), not
        // hidden by the Builders Club, and have not banned the player.
        var eligible = dbCtx
            .Furnitures.Where(x =>
                x.FurnitureDefinitionEntityId == definitionId && x.RoomEntityId != null
            )
            .Select(x => x.RoomEntityId!.Value)
            .Union(
                dbCtx
                    .BuildersClubFurnitures.Where(x =>
                        x.FurnitureDefinitionEntityId == definitionId
                    )
                    .Select(x => x.RoomEntityId)
            )
            .Join(dbCtx.Rooms, roomId => roomId, room => room.Id, (_, room) => room)
            .Where(room =>
                room.Id != fromRoomId.Value
                && room.DoorMode == RoomDoorModeType.Open
                && !room.HiddenByBc
                && !dbCtx.RoomBans.Any(ban =>
                    ban.RoomEntityId == room.Id
                    && ban.PlayerEntityId == playerId.Value
                    && ban.DateExpires > now
                )
            )
            .Select(room => new { room.Id, room.PlayersMax });

        var count = await eligible.CountAsync(ct);

        if (count == 0)
            return null;

        var limit = Math.Clamp(_roomConfig.HopperDestinationCandidates, 1, count);
        var first = await eligible
            .OrderBy(room => room.Id)
            .Skip(_random.Next(count))
            .Select(room => (int?)room.Id)
            .FirstOrDefaultAsync(ct)
            ?? 0;

        // From the first, round past the last to those before it.
        var rotated = eligible.OrderBy(room => room.Id < first).ThenBy(room => room.Id);
        var directory = _grainFactory.GetRoomDirectoryGrain();

        for (var read = 0; read < count; read += limit)
        {
            var rooms = await rotated.Skip(read).Take(limit).ToListAsync(ct);

            // Fewer than were counted: rooms changed meanwhile.
            if (rooms.Count == 0)
                break;

            // Not full: what the directory counts in each, against what the room takes (0: no
            // limit). A room that is not loaded has nobody in it.
            var populations = await directory.GetRoomPopulationsAsync(
                [.. rooms.Select(room => RoomId.Parse(room.Id))],
                ct
            );

            var open = rooms
                .Where(room =>
                    room.PlayersMax <= 0
                    || populations.GetValueOrDefault(RoomId.Parse(room.Id)) < room.PlayersMax
                )
                .ToList();

            if (open.Count == 0)
                continue;

            var picked = open[_random.Next(open.Count)];
            var hoppers = await dbCtx
                .Furnitures.Where(x =>
                    x.FurnitureDefinitionEntityId == definitionId && x.RoomEntityId == picked.Id
                )
                .Select(x => x.Id)
                .Concat(
                    dbCtx
                        .BuildersClubFurnitures.Where(x =>
                            x.FurnitureDefinitionEntityId == definitionId
                            && x.RoomEntityId == picked.Id
                        )
                        .Select(x => x.RoomObjectId)
                )
                .ToListAsync(ct);

            // Picked up since the rooms were read: none there to arrive in.
            if (hoppers.Count == 0)
                continue;

            return (RoomId.Parse(picked.Id), hoppers[_random.Next(hoppers.Count)]);
        }

        return null;
    }
}
