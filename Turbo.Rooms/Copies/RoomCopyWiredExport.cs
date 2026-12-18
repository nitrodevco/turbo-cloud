using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Primitives.Rooms.Wired.WebApi;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Storage;

namespace Turbo.Rooms.Copies;

/// <summary>
/// The wired boxes and variables of a room as a room copy writes them, read from what the room
/// stores of each box: <see cref="RoomCopyWiring"/> the other way round. A box keeps its ids, which
/// <see cref="RoomCopyWiring"/> exchanges where the room is built. What a box holds that is nobody
/// else's to have (a Web API add-on's keys, what a reward box gives) is not written, and neither is
/// what a variable holds for a player.
/// </summary>
internal sealed class RoomCopyWiredExport
{
    private readonly ILogger _logger;
    private readonly Dictionary<int, RoomCopySourceFurni> _furni;

    public RoomCopyWiredExport(IReadOnlyList<RoomCopySourceFurni> furni, ILogger logger)
    {
        _logger = logger;
        _furni = furni.ToDictionary(x => x.Id);
    }

    /// <summary>What the box's editor holds; null for any other furni, and for a box nobody has set.</summary>
    public RoomCopyWired? WiredOf(RoomCopySourceFurni box)
    {
        if (
            !RoomCopyFurniState.IsWiredBox(box.Definition.LogicName)
            || StoredOf(box) is not { } wired
        )
            return null;

        var kind = KindOf(box.Definition.LogicName);

        // Written unset, so building the room says that it comes unset.
        if (
            RoomCopyWiring.STAFF_BOXES.Contains(box.Definition.LogicName)
            || box.Definition.LogicName == WiredWebApiKeys.ADDON_LOGIC
        )
            return new() { Kind = kind };

        var specifics = wired.DefinitionSpecifics;

        return new()
        {
            Kind = kind,
            Ints = wired.IntParams,
            Text = RoomCopyWiring.SNAPSHOT_BOXES.Contains(box.Definition.LogicName)
                ? Remembered(box, wired.StuffIds)
                : wired.StringParam,
            Furni = Picks(wired.StuffIds),
            Furni2 = Picks(wired.StuffIds2),
            Variables = wired.VariableIds,
            FurniSources =
            [
                .. wired.FurniSources.Select(x =>
                    (int)WiredFurniSourceTypeExtensions.GetProtocolId(x.FirstOrDefault())
                ),
            ],
            UserSources =
            [
                .. wired.PlayerSources.Select(x =>
                    (int)WiredPlayerSourceTypeExtensions.GetProtocolId(x.FirstOrDefault())
                ),
            ],
            Delay = kind == WiredType.Action ? Number(specifics, 0) : null,
            Quantifier = kind == WiredType.Condition ? Number(specifics, 0) : null,
            IsFilter = kind == WiredType.Selector ? Flag(specifics, 0) : null,
            IsInvert = kind == WiredType.Selector ? Flag(specifics, 1) : null,
        };
    }

    /// <summary>The variables the room's boxes make, and those add-ons derive from them, by the ids the boxes use them by.</summary>
    public IReadOnlyList<RoomCopyVariable> Variables()
    {
        List<RoomCopyVariable> variables = [];

        foreach (var box in _furni.Values)
        {
            if (
                !box.Definition.LogicName.StartsWith(
                    RoomCopyWiring.VARIABLE_BOX_PREFIX,
                    StringComparison.Ordinal
                ) || StoredOf(box) is not { StringParam: { Length: > 0 } text } wired
            )
                continue;

            var name = WiredNameRules.NormalizeVariableName(
                text.Split(WiredTextField.SEPARATOR)[0]
            );

            if (name.Length == 0)
                continue;

            var (target, availability) = KeptFor(box.Definition.LogicName, wired);

            variables.Add(
                new()
                {
                    Id = WiredVariableId.OfBox(box.Id).ToString(),
                    Name = name,
                    Target = (int)target,
                    Availability = (int)availability,
                    Values = availability.IsPermanent() ? Values(box) : [],
                }
            );
            variables.AddRange(Derived(box, name, target, availability));
        }

        return variables;
    }

    /// <summary>The variables the add-ons on a box's tile derive from its own.</summary>
    private IEnumerable<RoomCopyVariable> Derived(
        RoomCopySourceFurni box,
        string name,
        WiredVariableTargetType target,
        WiredAvailabilityType availability
    ) =>
        from addon in _furni.Values
        where addon.Row.X == box.Row.X && addon.Row.Y == box.Row.Y && !addon.IsWall
        from part in RoomCopyWiring
            .DerivedBy(addon.Definition.LogicName)
            .Select((partName, index) => (Name: partName, Index: index))
        select new RoomCopyVariable
        {
            Id = WiredVariableId.OfBox(addon.Id, part.Index).ToString(),
            Name = $"{name}{RoomCopyWiring.SUB_VARIABLE_SEPARATOR}{part.Name}",
            Target = (int)target,
            Availability = (int)availability,
        };

    /// <summary>Whom a box's variable is for and how long it is kept. One made from another variable has both from that.</summary>
    private static (WiredVariableTargetType Target, WiredAvailabilityType Availability) KeptFor(
        string logic,
        WiredData wired
    )
    {
        WiredAvailabilityType At(int index) =>
            (WiredAvailabilityType)wired.IntParams.ElementAtOrDefault(index);

        return logic switch
        {
            WiredVariableFurni.LOGIC_NAME => (
                WiredVariableTargetType.Furni,
                At(WiredVariableFurni.AVAILABILITY_PARAM)
            ),
            WiredVariableRoom.LOGIC_NAME => (
                WiredVariableTargetType.Global,
                At(WiredVariableRoom.AVAILABILITY_PARAM)
            ),
            WiredVariableUser.LOGIC_NAME => (
                WiredVariableTargetType.User,
                At(WiredVariableUser.AVAILABILITY_PARAM)
            ),
            WiredVariableContext.LOGIC_NAME => (
                WiredVariableTargetType.Context,
                WiredAvailabilityType.Internal
            ),
            _ => (WiredVariableTargetType.None, WiredAvailabilityType.Unknown),
        };
    }

    /// <summary>What the box's variable holds for the room and its furni. What it holds for a player stays here.</summary>
    private ImmutableArray<RoomCopyVariableValue> Values(RoomCopySourceFurni box)
    {
        var id = WiredVariableId.OfBox(box.Id);
        var store = FurnitureExtraDataSections.Read<KeyValueStore>(
            box.ExtraData,
            ExtraDataSectionType.STORAGE,
            _logger
        );
        var values = ImmutableArray.CreateBuilder<RoomCopyVariableValue>();

        foreach (
            var (key, value) in (store?.Store ?? [])
                .Where(x => x.Key.VariableId == id)
                .OrderBy(x => x.Key.TargetId)
        )
        {
            if (key.TargetType == WiredVariableTargetType.Global)
                values.Add(new() { Value = value.Value });
            else if (
                key.TargetType == WiredVariableTargetType.Furni
                && _furni.TryGetValue(key.TargetId, out var furni)
            )
                values.Add(new() { Furni = furni.CopyId, Value = value.Value });
        }

        return values.ToImmutable();
    }

    private WiredData? StoredOf(RoomCopySourceFurni box) =>
        FurnitureExtraDataSections.Read<WiredData>(
            box.ExtraData,
            ExtraDataSectionType.WIRED,
            _logger
        );

    /// <summary>The picked furni still in the room: one that left leaves the box's picks too.</summary>
    private List<long> Picks(List<int> ids) =>
        [.. ids.Where(_furni.ContainsKey).Select(x => _furni[x].CopyId)];

    /// <summary>
    /// The furni a match box remembers, each as "id,state,rotation,x,y,altitude" whatever the box
    /// looks at of it, and a wall furni's offset along the wall after those.
    /// </summary>
    private string Remembered(RoomCopySourceFurni box, List<int> picks)
    {
        var floor = FurnitureExtraDataSections.Read<Dictionary<int, WiredFurniSnapshotEntry>>(
            box.ExtraData,
            WiredFurniSnapshotEntry.SECTION,
            _logger
        ) ?? [];
        var wall = FurnitureExtraDataSections.Read<Dictionary<int, WiredWallSnapshotEntry>>(
            box.ExtraData,
            WiredWallSnapshotEntry.SECTION,
            _logger
        ) ?? [];
        List<string> remembered = [];

        foreach (var id in picks)
        {
            if (!_furni.TryGetValue(id, out var furni))
                continue;

            if (floor.TryGetValue(id, out var stood))
                remembered.Add(
                    string.Join(
                        ',',
                        furni.CopyId,
                        stood.State,
                        stood.Rotation,
                        stood.X,
                        stood.Y,
                        stood.Z
                    )
                );
            else if (wall.TryGetValue(id, out var hung))
                remembered.Add(
                    string.Join(
                        ',',
                        furni.CopyId,
                        hung.State,
                        hung.Rotation,
                        hung.X,
                        hung.Y,
                        hung.Height,
                        hung.WallOffset
                    )
                );
        }

        return string.Join(';', remembered);
    }

    /// <summary>A wired box's kind, which the furni is named after. <c>RoomCopyWiringTests</c> holds this to the classes.</summary>
    internal static WiredType KindOf(string logic) =>
        logic.Split('_') switch
        {
            ["wf", "act", ..] => WiredType.Action,
            ["wf", "xtra", ..] => WiredType.Addon,
            ["wf", "cnd", ..] => WiredType.Condition,
            ["wf", "slc", ..] => WiredType.Selector,
            ["wf", "trg", ..] => WiredType.Trigger,
            ["wf", "var", ..] => WiredType.Variable,
            _ => WiredType.None,
        };

    private static int? Number(List<object> specifics, int index) =>
        specifics.ElementAtOrDefault(index) is JsonElement { ValueKind: JsonValueKind.Number } kept
            ? kept.GetInt32()
            : null;

    private static bool? Flag(List<object> specifics, int index) =>
        specifics.ElementAtOrDefault(index)
            is JsonElement { ValueKind: JsonValueKind.True or JsonValueKind.False } kept
            ? kept.GetBoolean()
            : null;
}
