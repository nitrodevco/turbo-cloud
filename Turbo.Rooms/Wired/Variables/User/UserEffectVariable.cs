using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.User;

/// <summary>
/// The effect the room is shown on the avatar, by id: a wired one while it covers what they wear
/// (official client capture 2026-12-23: 5 under a wired 5, 29 while swimming with it). It is not
/// "always available", so an avatar showing none does not hold it; it answered 0 and was held by
/// everyone.
/// </summary>
public sealed class UserEffectVariable(RoomGrain roomGrain) : UserEffectIdVariable(roomGrain)
{
    protected override string VariableName => "@effect";

    protected override WiredVariableGroupSubBandType SubBandType =>
        WiredVariableGroupSubBandType.Meta;

    protected override ushort Order => 110;

    protected override WiredVariableFlags Flags =>
        WiredVariableFlags.HasValue | WiredVariableFlags.HasTextConnector;

    protected override bool TryGetValueForAvatar(IRoomAvatar avatar, out WiredVariableValue value)
    {
        value = WiredVariableValue.Parse(avatar.ShownEffectId);

        return avatar.ShownEffectId != 0;
    }
}
