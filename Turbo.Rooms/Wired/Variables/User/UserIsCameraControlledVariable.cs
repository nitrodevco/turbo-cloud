using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.User;

/// <summary>
/// <c>@is_camera_controlled</c>: whether wired is steering the player's camera. Held or not,
/// with no value and nothing to write: "Control User Camera" takes a camera, "Stop Camera
/// Control", the user's skip or their leaving gives it back.
/// </summary>
public sealed class UserIsCameraControlledVariable(RoomGrain roomGrain)
    : UserFlagVariable<IRoomPlayer>(roomGrain)
{
    protected override string VariableName => "@is_camera_controlled";

    protected override WiredVariableGroupSubBandType SubBandType =>
        WiredVariableGroupSubBandType.Meta;

    // Right after @is_trading (80), before @wired_effect (76).
    protected override ushort Order => 78;

    protected override bool HasFlag(IRoomPlayer avatar) =>
        CinematicSystem.IsControlled(avatar.PlayerId);
}
