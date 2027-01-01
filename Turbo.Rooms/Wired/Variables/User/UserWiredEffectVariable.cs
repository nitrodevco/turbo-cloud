using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Wired.Variables.User;

/// <summary>
/// <c>@wired_effect</c>: the effect wired put over the avatar, by id. Every avatar holds it, at
/// 0 until something writes it. Writing it shows that effect over whatever the avatar wears but an
/// effect that covers it (<see cref="IRoomAvatar.EffectCoversWired"/>), and 0 takes it off again; it
/// is kept on the avatar only (<see cref="IRoomAvatar.WiredEffectId"/>),
/// so it is saved nowhere and gone when the avatar leaves.
/// </summary>
public sealed class UserWiredEffectVariable(RoomGrain roomGrain) : UserEffectIdVariable(roomGrain)
{
    protected override string VariableName => "@wired_effect";

    protected override WiredVariableGroupSubBandType SubBandType =>
        WiredVariableGroupSubBandType.Meta;

    // Right under @is_camera_controlled (78), before @favourite_group_id (70).
    protected override ushort Order => 76;

    protected override WiredVariableFlags Flags =>
        WiredVariableFlags.HasValue
        | WiredVariableFlags.CanWriteValue
        | WiredVariableFlags.AlwaysAvailable
        | WiredVariableFlags.HasTextConnector;

    public override Task<bool> SetValueAsync(
        IWiredExecutionContext ctx,
        WiredVariableKey key,
        WiredVariableValue value
    ) =>
        CanBind(key)
        && TryGetAvatarForKey(key, out var avatar)
        && (value.Value == WiredEffectParamRule.NONE || AvatarEffects.Has(value.ClampToInt()))
            ? AvatarModule.SetAvatarWiredEffectAsync(
                avatar.ObjectId,
                value.ClampToInt(),
                CancellationToken.None
            )
            : Task.FromResult(false);

    protected override bool TryGetValueForAvatar(IRoomAvatar avatar, out WiredVariableValue value)
    {
        value = WiredVariableValue.Parse(avatar.WiredEffectId);

        return true;
    }
}
