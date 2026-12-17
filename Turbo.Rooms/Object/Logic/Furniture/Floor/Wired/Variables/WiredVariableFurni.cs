using System.Collections.Generic;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;

[RoomObjectLogic(LOGIC_NAME)]
public class WiredVariableFurni(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredVariableLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "wf_var_furni";

    /// <summary>Which of its params says how long the variable is kept.</summary>
    internal const int AVAILABILITY_PARAM = 1;

    public override int WiredCode => (int)WiredVariableBoxType.Furni;

    protected override WiredVariableTargetType TargetType => WiredVariableTargetType.Furni;
    protected override int? AvailabilityParamIndex => AVAILABILITY_PARAM;
    protected override WiredAvailabilityType AvailabilityType =>
        _wiredData.GetIntParam<WiredAvailabilityType>(AVAILABILITY_PARAM);

    // Last update time with a value only, as the user variable's (WiredVariableUser.Flags).
    protected override WiredVariableFlags Flags =>
        ValueFlags(_wiredData.GetIntParam<bool>(0))
        | WiredVariableFlags.CanCreateAndDelete
        | WiredVariableFlags.CanInterceptChanges
        | WiredVariableFlags.CanReadCreationTime;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredBoolParamRule(false),
            new WiredEnumParamRule<WiredAvailabilityType>(
                WiredAvailabilityType.RoomActive,
                WiredAvailabilityType.RoomActive,
                WiredAvailabilityType.Persistent
            )
            {
                ErrorKey = WiredSaveErrors.VARIABLE_INVALID_AVAILABILITY,
            },
        ];
}
