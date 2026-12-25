using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains.Modules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A trap: using it arms it (state 1) or disarms it (0), and while it is armed a user who steps
/// onto it is held there and wears its effect for a time (Sulake's
/// <c>FreezeUserWithEffectFurniture</c>: the sand trap, the mouse trap, the snow trap). The effect
/// and the milliseconds are its definition's <c>customparams</c>: <c>163,3000</c>.
/// <para>
/// Official client capture 2026-12-23 and 2026-12-24 (mouse trap, snow trap, clown car, broken
/// baubles, water trap). The walk ends on it. As the step onto it begins its effect is sent, to be
/// shown 500 ms later when the step lands, over a wired one too; the effect kept before comes back
/// 3.5 s after the step began. A click to walk is dropped for the first 3 s and taken after that.
/// One whose effect is none (<c>0,3000</c>) holds as long and leaves the worn effect alone.
/// </para>
/// <para>
/// It stays armed, and catches again on every step onto it or from one of its tiles onto another.
/// What it does is over in its own time: disarming it or picking it up frees nobody early, and an
/// effect put on meanwhile (Freeze's) stays. Bots and pets are not caught, nor is one who stands on
/// it as it is armed.
/// </para>
/// </summary>
[RoomObjectLogic("effect_trap", NeedsCustomParams = true)]
public sealed class FurnitureEffectTrapLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    private const int DISARMED_STATE = 0;
    private const int ARMED_STATE = 1;

    private readonly int _effectId = AvatarEffectFurni.EffectIdOf(ctx.Definition) ?? 0;
    private readonly TimeSpan _holdTime = AvatarEffectFurni.HoldTimeOf(ctx.Definition);

    // Every trap in Habbo's furni data has the two states, whatever its asset draws: the guts
    // floor's has one picture for both.
    public override FurnitureUsageType GetUsagePolicy() => _ctx.Definition.UsagePolicy;

    public override bool HasUse() => true;

    public override int GetNextToggleableState() =>
        GetState() == DISARMED_STATE ? ARMED_STATE : DISARMED_STATE;

    public override int GetPrevToggleableState() => GetNextToggleableState();

    public override async Task OnWalkOnAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnWalkOnAsync(avatar, ct);
        await CatchAsync(avatar, ct);
    }

    public override async Task OnStepAcrossAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnStepAcrossAsync(avatar, ct);
        await CatchAsync(avatar, ct);
    }

    private async Task CatchAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        if (GetState() == DISARMED_STATE || avatar is not IRoomPlayer)
            return;

        RoomAvatarModule.EndWalkAfterStep(avatar);

        var stepMs = RoomConfig.AvatarTickMs;
        var landsAtMs = AvatarTickSystem.NextCycleAtMs;
        var holdMs = (long)_holdTime.TotalMilliseconds;

        avatar.HeldUntilMs = landsAtMs - stepMs + holdMs;

        if (_effectId > 0)
            await AvatarModule.SetAvatarEffectAsync(
                avatar.ObjectId,
                _effectId,
                AvatarEffectSource.Trap,
                ct,
                showAfterMs: stepMs,
                endsAtMs: landsAtMs + holdMs
            );
    }
}
