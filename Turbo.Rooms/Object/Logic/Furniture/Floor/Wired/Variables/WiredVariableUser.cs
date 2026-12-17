using System.Collections.Generic;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;

[RoomObjectLogic(LOGIC_NAME)]
public class WiredVariableUser(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredVariableLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "wf_var_user";

    /// <summary>Which of its params says how long the variable is kept.</summary>
    internal const int AVAILABILITY_PARAM = 0;

    public override int WiredCode => (int)WiredVariableBoxType.User;

    protected override WiredVariableTargetType TargetType => WiredVariableTargetType.User;
    protected override int? AvailabilityParamIndex => AVAILABILITY_PARAM;
    protected override WiredAvailabilityType AvailabilityType =>
        _wiredData.GetIntParam<WiredAvailabilityType>(AVAILABILITY_PARAM);

    // A variable with a value also tells when it was last written, one without only when it was
    // made: Habbo lists every furni, user and context variable a box makes with
    // canReadLastUpdateTime equal to hasValue (official client capture, 2026-10-13..10-25), and the
    // Variable Age editor greys "Last update time" out without it (conditions/VariableAge.as:91-105).
    protected override WiredVariableFlags Flags =>
        ValueFlags(_wiredData.GetIntParam<bool>(1))
        | WiredVariableFlags.CanCreateAndDelete
        | WiredVariableFlags.CanInterceptChanges
        | WiredVariableFlags.CanReadCreationTime;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredEnumParamRule<WiredAvailabilityType>(
                WiredAvailabilityType.UserActive,
                WiredAvailabilityType.UserActive,
                WiredAvailabilityType.Persistent,
                WiredAvailabilityType.Shared
            )
            {
                ErrorKey = WiredSaveErrors.VARIABLE_INVALID_AVAILABILITY,
            },
            new WiredBoolParamRule(false),
        ];
}
