using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Primitives.Texts;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Modules;

namespace Turbo.Rooms.Copies;

/// <summary>
/// Reads a copy against this hotel. The plan staff are shown and the room that is built both start
/// from the draft this makes, so the one says what the other does.
/// </summary>
internal sealed class RoomCopyDrafter(
    IFurnitureDefinitionProvider definitions,
    IRoomModelProvider models,
    RoomConfig roomConfig,
    WiredConfig wiredConfig
)
{
    /// <param name="toHotel">Writes what the copy names of clothing, effects and pets in this hotel's numbers.</param>
    public RoomCopyOutcome<RoomCopyDraft> Draft(RoomCopy copy, ContentTranslation toHotel)
    {
        if (copy.Format != RoomCopy.FORMAT)
            return RoomCopyOutcome<RoomCopyDraft>.Refused(
                "This is not a room file. Export saves one on a room's page in a hotel's panel, and the QX script \"Room Copy\" saves one of a room on Habbo."
            );

        if (copy.Version is < 1 or > RoomCopy.VERSION)
            return RoomCopyOutcome<RoomCopyDraft>.Refused(
                $"This room file has layout {copy.Version}; this hotel reads up to {RoomCopy.VERSION}."
            );

        if (copy.Room is not { } room || copy.Model is not { } model)
            return RoomCopyOutcome<RoomCopyDraft>.Refused(
                "This room file has no room in it: the script was stopped before it read one."
            );

        var wallScale = RoomCopyWallScale.Of(model, roomConfig.DefaultRoomScale);

        if (!wallScale.IsKnown)
            return RoomCopyOutcome<RoomCopyDraft>.Refused(
                $"This room file counts its wall furni's places at a scale of {(int)wallScale.From}; a room's is 32 or 64."
            );

        var notes = new RoomCopyNotes();

        if (ReadFloorPlan(model, notes, out var problem) is not { } floorPlan)
            return RoomCopyOutcome<RoomCopyDraft>.Refused(problem);

        foreach (var note in copy.Summary?.Notes ?? [])
            notes.Add(note);

        if (!copy.Complete)
            notes.Add("The script was stopped before it finished, so the room is not whole");

        RoomCopySettingsWriter.Note(room, notes);
        copy = RoomCopyNumbers.Write(copy, toHotel, definitions);

        foreach (var name in toHotel.Missing)
            notes.Add($"This hotel has no {name}: what has it in the file comes without it");

        var missing = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var furni = new List<RoomCopyDraftFurni>(copy.FloorItems.Count + copy.WallItems.Count);

        foreach (var item in copy.FloorItems)
        {
            if (DraftFloor(item, floorPlan, missing, notes) is { } draft)
                furni.Add(draft);
        }

        foreach (var item in copy.WallItems)
        {
            if (DraftWall(item, wallScale, missing, notes) is { } draft)
                furni.Add(draft);
        }

        return RoomCopyOutcome<RoomCopyDraft>.Of(
            new()
            {
                Room = room,
                Model = model,
                Paint = copy.Paint ?? new(),
                Name = ClientText.Truncate(room.Name, roomConfig.RoomNameMaxLength),
                Description = ClientText.Truncate(
                    room.Description,
                    roomConfig.RoomDescriptionMaxLength
                ),
                FloorPlan = floorPlan,
                Furni = furni,
                WallScale = wallScale,
                Bots = RoomCopyUnits.Bots(copy.Bots, floorPlan, notes),
                Pets = RoomCopyUnits.Pets(copy.Pets, floorPlan, notes),
                Variables = copy.Variables,
                Missing =
                [
                    .. missing
                        .OrderByDescending(x => x.Value)
                        .ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                        .Select(x => new RoomCopyMissingFurni(x.Key, x.Value)),
                ],
                MissingContent = toHotel.Missing,
                Notes = notes,
            }
        );
    }

    private RoomCopyFloorPlan? ReadFloorPlan(
        RoomCopyModel model,
        RoomCopyNotes notes,
        out string problem
    )
    {
        var rows = string.Join('\r', model.Map);

        if (!models.TryCompile(rows, out var compiled, out var reason))
        {
            problem = $"The copy's floor plan does not read: {reason}.";

            return null;
        }

        var maxAxis = roomConfig.FloorPlanMaxAxisLength;

        if (compiled.Width > maxAxis || compiled.Height > maxAxis)
        {
            problem =
                $"The copy's floor plan is {compiled.Width}x{compiled.Height}; a room here is at most {maxAxis} on a side.";

            return null;
        }

        var doorX = model.DoorX;
        var doorY = model.DoorY;

        bool IsOpen(int index) => compiled.Flags[index].Has(RoomTileFlags.Open);

        if (
            doorX < 0
            || doorY < 0
            || doorX >= compiled.Width
            || doorY >= compiled.Height
            || !IsOpen(doorY * compiled.Width + doorX)
        )
        {
            var open = Enumerable.Range(0, compiled.Flags.Length).FirstOrDefault(IsOpen, -1);

            if (open < 0)
            {
                problem = "The copy's floor plan has no open tile.";

                return null;
            }

            (doorY, doorX) = Math.DivRem(open, compiled.Width);
            notes.Add("The door is on no tile of the floor plan and is put on the first open one");
        }

        problem = string.Empty;

        return new(
            rows.ToLowerInvariant(),
            compiled.Width,
            compiled.Height,
            doorX,
            doorY,
            RoomMapModule.ReadRotation(model.DoorDirection, Rotation.North)
        );
    }

    private RoomCopyDraftFurni? DraftFloor(
        RoomCopyFloorItem item,
        RoomCopyFloorPlan floorPlan,
        Dictionary<string, int> missing,
        RoomCopyNotes notes
    )
    {
        if (IsTemporary(item.Temporary, notes))
            return null;

        if (Definition(item.Name, ProductType.Floor, item.Sprite, missing) is not { } definition)
            return null;

        if (!floorPlan.Holds(item.X, item.Y))
        {
            notes.Add("Furni outside the floor plan are left out");

            return null;
        }

        var logic = definition.LogicName;

        if (!MayBeMade(definition, logic, notes))
            return null;

        return new()
        {
            CopyId = item.Id,
            Definition = definition,
            Position = new(
                item.X,
                item.Y,
                item.Z,
                RoomMapModule.ReadRotation(item.Rotation, Rotation.North),
                null
            ),
            State = RoomCopyFurniState.StateOf(item.Data),
            Sections = RoomCopyFurniState.OfFloor(item, logic, wiredConfig, notes),
            Floor = item,
        };
    }

    private RoomCopyDraftFurni? DraftWall(
        RoomCopyWallItem item,
        RoomCopyWallScale wallScale,
        Dictionary<string, int> missing,
        RoomCopyNotes notes
    )
    {
        if (IsTemporary(item.Temporary, notes))
            return null;

        if (Definition(item.Name, ProductType.Wall, item.Sprite, missing) is not { } definition)
            return null;

        if (!WallPosition.TryParse(item.Position, out var at))
        {
            notes.Add("Wall furni whose place does not read are left out");

            return null;
        }

        var logic = definition.LogicName;

        if (!MayBeMade(definition, logic, notes))
            return null;

        if (wallScale.Changes)
            notes.Add(
                $"Wall furni counted at a wall scale of {(int)wallScale.From} are recounted at this hotel's {(int)wallScale.To}, so they hang where they did"
            );

        return new()
        {
            CopyId = -item.Id,
            Definition = definition,
            Position = new(
                at.X,
                at.Y,
                wallScale.Height(at.Z),
                at.Rotation,
                wallScale.Offset(at.WallOffset)
            ),
            State = RoomCopyFurniState.StateOf(item.State),
            Sections = RoomCopyFurniState.OfWall(item, logic, notes),
        };
    }

    private static bool IsTemporary(bool temporary, RoomCopyNotes notes)
    {
        if (temporary)
            notes.Add("Furni wired made for a while, and rented ones, are left out");

        return temporary;
    }

    private FurnitureDefinitionSnapshot? Definition(
        string? name,
        ProductType type,
        int sprite,
        Dictionary<string, int> missing
    )
    {
        var definition = definitions.DefinitionOf(name, type, sprite);

        if (definition is null)
        {
            var kind = type == ProductType.Wall ? "wall" : "floor";
            var unknown = string.IsNullOrWhiteSpace(name) ? $"{kind} sprite {sprite}" : name;

            missing[unknown] = missing.GetValueOrDefault(unknown) + 1;
        }

        return definition;
    }

    /// <summary>
    /// Whether a copy may make one: not a furni that is money, nor a present nobody can say the
    /// contents of, nor a recycler prize box, which would come out holding nothing.
    /// </summary>
    private static bool MayBeMade(
        FurnitureDefinitionSnapshot definition,
        string logic,
        RoomCopyNotes notes
    )
    {
        if (CreditFurniValue.TryParse(definition.Name, out _))
        {
            notes.Add("Credit furni are left out: they are worth credits here");

            return false;
        }

        if (logic == PresentData.LOGIC_NAME)
        {
            notes.Add("Presents are left out: nobody but their owner is told what is in one");

            return false;
        }

        if (logic == EcotronBox.LOGIC_NAME)
        {
            notes.Add("Recycler prize boxes are left out: a copy would hold no prize");

            return false;
        }

        return true;
    }
}
