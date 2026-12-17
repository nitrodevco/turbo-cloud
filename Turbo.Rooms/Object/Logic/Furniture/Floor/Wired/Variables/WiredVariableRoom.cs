using System.Collections.Generic;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;

[RoomObjectLogic(LOGIC_NAME)]
public class WiredVariableRoom(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredVariableLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "wf_var_room";

    /// <summary>Which of its params says how long the variable is kept.</summary>
    internal const int AVAILABILITY_PARAM = 0;

    public override int WiredCode => (int)WiredVariableBoxType.Global;

    protected override WiredVariableTargetType TargetType => WiredVariableTargetType.Global;

    protected override int? AvailabilityParamIndex => AVAILABILITY_PARAM;
    protected override WiredAvailabilityType AvailabilityType =>
        _wiredData.GetIntParam<WiredAvailabilityType>(AVAILABILITY_PARAM);

    protected override WiredVariableFlags Flags =>
        WiredVariableFlags.HasValue
        | WiredVariableFlags.CanWriteValue
        | WiredVariableFlags.CanInterceptChanges
        | WiredVariableFlags.AlwaysAvailable
        | WiredVariableFlags.CanReadLastUpdateTime;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredEnumParamRule<WiredAvailabilityType>(
                WiredAvailabilityType.RoomActive,
                WiredAvailabilityType.RoomActive,
                WiredAvailabilityType.Persistent,
                WiredAvailabilityType.Shared
            )
            {
                ErrorKey = WiredSaveErrors.VARIABLE_INVALID_AVAILABILITY,
            },
        ];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots()
    {
        var snapshot = GetVarSnapshot();

        return
        [
            new WiredVariableInfoAndValueSnapshot()
            {
                ContextType = WiredContextType.VariableInfoAndValue,
                Variable = snapshot,
                Value = TryGetValue(
                    new WiredVariableKey(snapshot.VariableId, snapshot.TargetType, 0),
                    out var value
                )
                    ? value
                    : WiredVariableValue.Default,
            },
        ];
    }
}
