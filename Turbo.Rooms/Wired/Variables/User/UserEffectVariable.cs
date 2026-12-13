using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.User;

/// <summary>
/// The effect the avatar is wearing, by id. It is not "always available", so an avatar wearing
/// none does not hold it; it answered 0 and was held by everyone.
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
        value = WiredVariableValue.Parse(avatar.EffectId);

        return avatar.EffectId != 0;
    }
}
