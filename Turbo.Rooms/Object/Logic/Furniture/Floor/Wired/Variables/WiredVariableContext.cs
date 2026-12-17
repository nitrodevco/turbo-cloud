using System.Collections.Generic;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;

[RoomObjectLogic(LOGIC_NAME)]
public class WiredVariableContext(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredVariableLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "wf_var_context";

    public override int WiredCode => (int)WiredVariableBoxType.Context;

    protected override WiredVariableTargetType TargetType => WiredVariableTargetType.Context;
    protected override WiredAvailabilityType AvailabilityType => WiredAvailabilityType.Internal;

    // Last update time with a value only, as the user variable's (WiredVariableUser.Flags).
    protected override WiredVariableFlags Flags =>
        ValueFlags(_wiredData.GetIntParam<bool>(0))
        | WiredVariableFlags.CanCreateAndDelete
        | WiredVariableFlags.CanReadCreationTime;

    public override List<IWiredParamRule> GetIntParamRules() => [new WiredBoolParamRule(false)];
}
