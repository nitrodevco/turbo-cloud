using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A pressure plate that also gives whoever stops on it its effect, to keep (Sulake's
/// <c>SwitchStateActionWithAvatarEffectFurniture</c>: the new-user room's effect tiles
/// <c>room_noob_fx1</c> to <c>fx4</c> and <c>room_noob_fxremove</c>, whose effect is none, the
/// advert tiles, the flying carpet). The effect is its definition's <c>customparams</c>.
/// <para>
/// Official client capture 2026-12-24 (present trap, star shower, bauble trap): it is pressed from
/// the step onto it to the step off it, and the effect goes on one avatar cycle after a walk ends
/// on it, also for one who steps off that very cycle. Who only walks across it gets none. A bot
/// gets it too; a pet presses it and gets none.
/// </para>
/// </summary>
[RoomObjectLogic("effect_tile", NeedsCustomParams = true)]
public sealed class FurnitureEffectTileLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurniturePressurePlateLogic(stuffDataFactory, ctx)
{
    private readonly int? _effectId = AvatarEffectFurni.EffectIdOf(ctx.Definition);

    /// <summary>Who stepped onto it and has not stopped on it yet.</summary>
    private readonly HashSet<RoomObjectId> _arriving = [];

    /// <summary>Who stopped on it, and when they get its effect (room clock).</summary>
    private readonly Dictionary<RoomObjectId, long> _dueAtMs = [];

    public override async Task OnWalkOnAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnWalkOnAsync(avatar, ct);

        if (_effectId is not null && avatar is not IRoomPet)
            _arriving.Add(avatar.ObjectId);
    }

    public override async Task OnWalkOffAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        _arriving.Remove(avatar.ObjectId);

        await base.OnWalkOffAsync(avatar, ct);
    }

    public override async Task OnInvokeAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnInvokeAsync(avatar, ct);

        if (!_arriving.Remove(avatar.ObjectId))
            return;

        _dueAtMs[avatar.ObjectId] = AvatarTickSystem.NextCycleAtMs;

        GiveNextLater();
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        _arriving.Clear();
        _dueAtMs.Clear();

        return base.OnPickupAsync(ctx, ct);
    }

    protected override async Task LookAgainAsync(CancellationToken ct)
    {
        var now = NowMs();

        foreach (var (objectId, dueAtMs) in _dueAtMs.ToArray())
        {
            if (dueAtMs > now)
                continue;

            _dueAtMs.Remove(objectId);

            await AvatarModule.SetAvatarEffectAsync(objectId, _effectId ?? 0, ct);
        }

        await base.LookAgainAsync(ct);

        GiveNextLater();
    }

    // The plate's own next look is no sooner, so this one does for both.
    private void GiveNextLater()
    {
        if (_dueAtMs.Count > 0)
            TimerSystem.ScheduleAt(_ctx.ObjectId, _dueAtMs.Values.Min(), LookAgainAsync);
    }
}
