using System;
using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.User;

/// <summary>
/// The dance the avatar is doing, by the client's own numbering. It is not "always available",
/// so an avatar standing still does not hold it.
/// </summary>
public sealed class UserDanceVariable(RoomGrain roomGrain) : UserVariable<IRoomAvatar>(roomGrain)
{
    protected override string VariableName => "@dance";

    protected override WiredVariableGroupSubBandType SubBandType =>
        WiredVariableGroupSubBandType.Meta;

    protected override ushort Order => 60;

    protected override WiredVariableFlags Flags =>
        WiredVariableFlags.HasValue | WiredVariableFlags.HasTextConnector;

    private IEnumerable<int> TextIds => Enum.GetValues<AvatarDanceType>().Select(x => (int)x);

    protected internal override string TextPrefix =>
        WiredTextConnectors.Prefix(WiredTextConnectors.DANCE_KEY);

    protected override Dictionary<WiredVariableValue, string> GetTextConnectors() =>
        WiredTextConnectors.ForIds(Texts, WiredTextConnectors.DANCE_KEY, TextIds);

    protected override bool TryGetValueForAvatar(IRoomAvatar avatar, out WiredVariableValue value)
    {
        value = WiredVariableValue.Parse((int)avatar.DanceType);

        return avatar.DanceType != AvatarDanceType.None;
    }
}
