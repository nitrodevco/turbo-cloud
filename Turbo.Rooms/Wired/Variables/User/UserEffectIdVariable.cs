using System.Collections.Generic;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.User;

/// <summary>
/// A user variable whose value is an avatar effect id, named in the editor by the hotel's own
/// effect texts. <c>@effect</c> and <c>@wired_effect</c> differ in which effect they read and in
/// whether an avatar without one holds the variable.
/// </summary>
public abstract class UserEffectIdVariable(RoomGrain roomGrain)
    : UserVariable<IRoomAvatar>(roomGrain)
{
    private IEnumerable<int> TextIds => WiredTextConnectors.UpTo(WiredConfig.MaxEffectId);

    protected internal override string TextPrefix =>
        WiredTextConnectors.Prefix(WiredTextConnectors.EFFECT_KEY);

    protected override Dictionary<WiredVariableValue, string> GetTextConnectors() =>
        WiredTextConnectors.ForIds(Texts, WiredTextConnectors.EFFECT_KEY, TextIds);
}
