using System.Collections.Generic;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Object.Logic;

namespace Turbo.Rooms.Copies;

/// <summary>The logic a room runs each kind of furni on, for who reads or writes a room copy without loading the room.</summary>
internal sealed class RoomCopyLogics(IRoomObjectLogicProvider logics, RoomConfig roomConfig)
{
    private readonly HashSet<string> _registered = [.. logics.LogicTypes];

    public string Of(FurnitureDefinitionSnapshot definition) =>
        RoomObjectLogics.Resolve(
            definition.LogicName,
            definition,
            _registered.Contains,
            roomConfig.WaterAreaLogicByDefinition
        );
}
