using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots.Furniture;
using Turbo.Rooms.Object.Logic.Furniture.Wall;

namespace Turbo.Rooms.Copies;

/// <summary>
/// A room's furni as a room copy writes them: <see cref="RoomCopyFurniState"/> the other way round.
/// What is written of a furni is what who stands in the room sees of it. What the room keeps beside
/// that (a present's contents, who rents a space, the players on a highscore board) is not.
/// </summary>
internal sealed class RoomCopyFurniExport(
    IReadOnlyList<RoomCopySourceFurni> furni,
    IFurnitureDefinitionProvider definitions,
    ILogger logger
)
{
    private readonly RoomCopyWiredExport _wired = new(furni, logger);

    /// <summary>A furni's state as its row keeps it, whatever shape it has: the parts of the ones that have more than data are null on the rest.</summary>
    private sealed record StoredState
    {
        public JsonElement Data { get; init; }
        public int? Result { get; init; }
        public int? Hits { get; init; }
        public int? Target { get; init; }
        public int? ScoreType { get; init; }
        public int? ClearType { get; init; }
        public int UniqueNumber { get; init; }
    }

    public IReadOnlyList<RoomCopyFloorItem> Floor() =>
        [.. furni.Where(x => !x.IsWall).Select(FloorItem)];

    public IReadOnlyList<RoomCopyWallItem> Walls() =>
        [.. furni.Where(x => x.IsWall).Select(WallItem)];

    public IReadOnlyList<RoomCopyVariable> Variables() => _wired.Variables();

    private RoomCopyFloorItem FloorItem(RoomCopySourceFurni item) =>
        new()
        {
            Id = item.Id,
            Name = item.Definition.Name,
            Sprite = item.Definition.SpriteId,
            X = item.Row.X,
            Y = item.Row.Y,
            Z = item.Row.Z,
            Rotation = (int)item.Row.Rotation,
            Extra = TeleportFurniture.IsLinkedPair(item.Definition.LogicName, item.Definition.Name)
                ? Section<RoomLinkerData>(item, RoomLinkerData.SECTION)?.ItemId ?? 0
                : 0,
            Data = IsTold(item) ? StateOf(item) : null,
            Wired = _wired.WiredOf(item),
            Contract = Section<WiredContractData>(item, WiredContractData.SECTION)
                is { Contract: { } contract }
                ? RoomCopyContracts.Describe(contract, definitions)
                : null,
            Label = Section<FurnitureLabelData>(item, FurnitureLabelData.SECTION) is { } label
                ? new()
                {
                    Text = label.Text,
                    Color = label.BubbleColor,
                    Visibility = (int)label.Visibility,
                    AlwaysOpen = label.AlwaysOpen,
                }
                : null,
        };

    private RoomCopyWallItem WallItem(RoomCopySourceFurni item)
    {
        var state = RoomCopyFurniState.TextOf(StateOf(item));
        var note = item.Definition.LogicName == FurnitureStickieLogic.LOGIC_NAME;
        var (color, text) = StickieColors.Split(state ?? string.Empty);

        return new()
        {
            Id = item.Id,
            Name = item.Definition.Name,
            Sprite = item.Definition.SpriteId,
            Position = new WallPosition(
                item.Row.X,
                item.Row.Y,
                item.Row.WallOffset,
                item.Row.Z,
                item.Row.Rotation
            ).ToString(),
            State = note ? color : state,
            Sticky = note ? new() { Color = color, Text = text } : null,
            Presets =
                item.Definition.LogicName == FurnitureDimmerLogic.LOGIC_NAME
                    ?
                    [
                        .. DimmerStates
                            .PresetsOver(
                                Section<List<DimmerPresetSnapshot>>(
                                    item,
                                    DimmerPresetSnapshot.SECTION
                                )
                            )
                            .Select(x => new RoomCopyDimmerPreset
                            {
                                Id = x.Id,
                                Type = x.Type,
                                Color = x.Color,
                                Brightness = x.Brightness,
                                KeepFurniLights = x.KeepFurnitureLights,
                            }),
                    ]
                    : null,
        };
    }

    /// <summary>
    /// Whether a furni's state goes in the file: not a wired box's, which is its last flash, nor a
    /// present's, which names who it is from.
    /// </summary>
    private static bool IsTold(RoomCopySourceFurni item) =>
        !RoomCopyFurniState.IsWiredBox(item.Definition.LogicName)
        && item.Definition.LogicName != PresentData.LOGIC_NAME;

    private RoomCopyStuffData? StateOf(RoomCopySourceFurni item)
    {
        if (Section<StoredState>(item, ExtraDataSectionType.STUFF) is not { } stored)
            return null;

        var data = stored.Data;

        return data.ValueKind switch
        {
            JsonValueKind.Object => new()
            {
                Kind = RoomCopyStuffKind.Map,
                Map = data.EnumerateObject().ToDictionary(x => x.Name, x => (string?)Text(x.Value)),
                LimitedNumber = stored.UniqueNumber,
            },
            JsonValueKind.Array when data.EnumerateArray().Any(IsNumber) => new()
            {
                Kind = RoomCopyStuffKind.Numbers,
                Numbers = [.. data.EnumerateArray().Where(IsNumber).Select(x => x.GetInt32())],
                LimitedNumber = stored.UniqueNumber,
            },
            JsonValueKind.Array => new()
            {
                Kind = RoomCopyStuffKind.Strings,
                Strings = [.. data.EnumerateArray().Select(Text)],
                LimitedNumber = stored.UniqueNumber,
            },
            JsonValueKind.Undefined or JsonValueKind.Null => null,
            _ => new()
            {
                Kind =
                    stored.ScoreType is not null ? RoomCopyStuffKind.Highscore
                    : stored.Hits is not null ? RoomCopyStuffKind.Crackable
                    : stored.Result is not null ? RoomCopyStuffKind.Vote
                    : RoomCopyStuffKind.Legacy,
                Value = Text(data),
                Result = stored.Result ?? 0,
                Hits = stored.Hits ?? 0,
                Target = stored.Target ?? 0,
                ScoreType = stored.ScoreType ?? 0,
                ClearType = stored.ClearType ?? 0,
                LimitedNumber = stored.UniqueNumber,
            },
        };

        static bool IsNumber(JsonElement element) => element.ValueKind == JsonValueKind.Number;

        static string Text(JsonElement element) =>
            element.ValueKind == JsonValueKind.Null ? string.Empty : element.ToString();
    }

    private TSection? Section<TSection>(RoomCopySourceFurni item, string section)
        where TSection : class =>
        FurnitureExtraDataSections.Read<TSection>(item.ExtraData, section, logger);
}
