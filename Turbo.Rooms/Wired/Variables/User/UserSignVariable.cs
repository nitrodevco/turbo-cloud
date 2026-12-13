using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.User;

/// <summary>
/// The sign the avatar is holding up, by the client's own numbering: the digits are zero to
/// ten and the rest are pictures. It is not "always available", so an avatar holding up no
/// sign does not hold it; zero is itself a sign.
/// </summary>
public sealed class UserSignVariable(RoomGrain roomGrain) : UserVariable<IRoomAvatar>(roomGrain)
{
    /// <summary>The highest sign the client's editor offers; the list is the signs it can draw.</summary>
    private const int MAX_SIGN = 17;

    protected override string VariableName => "@sign";

    protected override WiredVariableGroupSubBandType SubBandType =>
        WiredVariableGroupSubBandType.Meta;

    protected override ushort Order => 50;

    protected override WiredVariableFlags Flags =>
        WiredVariableFlags.HasValue | WiredVariableFlags.HasTextConnector;

    private IEnumerable<int> TextIds => Enumerable.Range(0, MAX_SIGN + 1);

    protected internal override string TextPrefix =>
        WiredTextConnectors.Prefix(WiredTextConnectors.SIGN_KEY);

    protected override Dictionary<WiredVariableValue, string> GetTextConnectors() =>
        WiredTextConnectors.ForIds(Texts, WiredTextConnectors.SIGN_KEY, TextIds);

    protected override bool TryGetValueForAvatar(IRoomAvatar avatar, out WiredVariableValue value)
    {
        value = WiredVariableValue.Default;

        if (
            !avatar.Statuses.TryGetValue(AvatarStatusType.Sign, out var sign)
            || !int.TryParse(sign, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
        )
            return false;

        value = WiredVariableValue.Parse(id);

        return true;
    }
}
