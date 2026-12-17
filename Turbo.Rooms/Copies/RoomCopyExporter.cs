using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Room;
using Turbo.Furniture;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Copies;

namespace Turbo.Rooms.Copies;

/// <summary>
/// Writes a room as a copy from its rows: the room and its plan, its furni with the ones the Builders
/// Club lent, its bots and pets. Furni go in the order of their ids, which a room made from the copy
/// gives them again: where wired asks which box or furni is first, the new room answers as this one.
/// </summary>
internal sealed class RoomCopyExporter(
    IFurnitureDefinitionProvider definitions,
    RoomCopyLogics logics,
    ILogger logger
)
{
    /// <summary>The room with the plan and the owner a copy names; null when there is none.</summary>
    public static Task<RoomEntity?> FindAsync(
        TurboDbContext dbCtx,
        int roomId,
        CancellationToken ct
    ) =>
        dbCtx
            .Rooms.AsNoTracking()
            .Include(x => x.RoomModelEntity)
            .Include(x => x.PlayerEntity)
            .SingleOrDefaultAsync(x => x.Id == roomId, ct);

    public async Task<RoomCopy> WriteAsync(
        TurboDbContext dbCtx,
        RoomEntity room,
        CancellationToken ct
    )
    {
        var notes = new RoomCopyNotes();
        var furni = await FurniAsync(dbCtx, room.Id, notes, ct).ConfigureAwait(false);
        var groupName = await dbCtx
            .Guilds.Where(x => x.RoomEntityId == room.Id)
            .Select(x => x.Name)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
        var bots = await dbCtx
            .Bots.AsNoTracking()
            .Where(x => x.RoomEntityId == room.Id)
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var pets = await dbCtx
            .Pets.AsNoTracking()
            .Where(x => x.RoomEntityId == room.Id)
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var export = new RoomCopyFurniExport(furni, definitions, logger);

        return new()
        {
            Format = RoomCopy.FORMAT,
            Version = RoomCopy.VERSION,
            Complete = true,
            Room = RoomCopySettingsWriter.Describe(room, groupName),
            Model = RoomCopySettingsWriter.DescribeModel(room),
            Paint = new()
            {
                Floor = room.PaintFloor,
                Wallpaper = room.PaintWall,
                Landscape = room.PaintLandscape,
            },
            FloorItems = export.Floor(),
            WallItems = export.Walls(),
            Variables = export.Variables(),
            Bots = [.. bots.Select(RoomCopyUnits.Describe)],
            Pets = [.. pets.Select(RoomCopyUnits.Describe)],
            Summary = new() { Notes = [.. notes.ToImmutable().Select(x => x.Text)] },
        };
    }

    private async Task<IReadOnlyList<RoomCopySourceFurni>> FurniAsync(
        TurboDbContext dbCtx,
        int roomId,
        RoomCopyNotes notes,
        CancellationToken ct
    )
    {
        var owned = await dbCtx
            .Furnitures.AsNoTracking()
            .Where(x => x.RoomEntityId == roomId)
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var borrowed = await dbCtx
            .BuildersClubFurnitures.AsNoTracking()
            .Where(x => x.RoomEntityId == roomId)
            .OrderBy(x => x.RoomObjectId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        List<RoomCopySourceFurni> furni = new(owned.Count + borrowed.Count);

        foreach (var row in owned)
            Add(row.Id, row.FurnitureDefinitionEntityId, row);

        foreach (var row in borrowed)
            Add(row.RoomObjectId, row.FurnitureDefinitionEntityId, row);

        return furni;

        void Add(int id, int definitionId, IPlacedFurnitureEntity row)
        {
            // The room skips such a furni too (RoomItemsProvider): nothing says what it is.
            if (definitions.TryGetDefinition(definitionId) is not { } definition)
            {
                logger.LogWarning(
                    "Furniture {ItemId} of room {RoomId} is left out of its copy: the hotel has no definition {DefinitionId}",
                    id,
                    roomId,
                    definitionId
                );
                notes.Add("Furni the hotel it came from has no definition of are not in the file");

                return;
            }

            var extraData = new ExtraData(row.ExtraData);

            if (extraData.TryGetSection(YoutubeDisplayData.SECTION, out _))
                notes.Add("Video displays come without the playlist they were set to");

            furni.Add(new(id, row, definition, logics.Of(definition), extraData));
        }
    }
}
