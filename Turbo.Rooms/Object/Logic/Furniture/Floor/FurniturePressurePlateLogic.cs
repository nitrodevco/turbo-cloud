using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A plate that is pressed while somebody stands on it, a user, a pet or a bot alike: the pressure
/// plate, the ring plate and the two arrow plates (<c>wf_pressureplate</c>, <c>wf_ringplate</c>,
/// <c>wf_arrowplate</c>, <c>wf_arrowplate_8dir</c>; <c>SwitchStateActionFurniture</c> in Habbo's
/// furni files). It goes down (<see cref="PressurePlateStates"/>) as one steps on and up again once
/// none is left on it, which is what wired's Furni State Is Changed hears. Nobody may use it: every
/// plate in Habbo's own rooms arrives with usage 0 (<c>AlignWiredGameFurniUsage</c>'s capture).
/// Wired may still set its state, which then holds until the next step on or off it. An effect tile
/// and an effect area are plates too, that put an effect on whoever presses them.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurniturePressurePlateLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "pressure_plate";

    // Who stands on it decides its state, so there is none to store.
    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    /// <summary>Whether its state shows that it is stood on; water's is its shore.</summary>
    protected virtual bool ShowsPressed => true;

    /// <summary>Whether this avatar presses it by standing on it.</summary>
    protected virtual bool IsPressedBy(IRoomAvatar avatar) => true;

    // Whether somebody was on it when it last looked. Not its state: wired may have set that since.
    private bool _wasHeldDown;

    private bool LookWhetherHeldDown() =>
        _wasHeldDown =
            ShowsPressed
            && AvatarModule.GetAvatarsOnItem(_ctx.RoomObject, standingOnIt: true).Any(IsPressedBy);

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        if (ShowsPressed && GetState() != PressurePlateStates.RELEASED)
            await SetStateAsync(PressurePlateStates.RELEASED, refresh: false);

        await base.OnAttachAsync(ct);
    }

    public override async Task OnPlaceAsync(ActionContext ctx, CancellationToken ct)
    {
        await base.OnPlaceAsync(ctx, ct);
        await SettleAsync();
    }

    public override async Task OnMoveAsync(ActionContext ctx, int prevIdx, CancellationToken ct)
    {
        await base.OnMoveAsync(ctx, prevIdx, ct);
        await SettleAsync();
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);

        return base.OnPickupAsync(ctx, ct);
    }

    public override async Task OnWalkOnAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnWalkOnAsync(avatar, ct);
        await SettleAsync();
    }

    // One who is on it without a step: a pet or bot put down on it, or there as the room loads,
    // and anybody once the furni between them and it is taken away.
    public override async Task OnInvokeAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnInvokeAsync(avatar, ct);

        if (!_wasHeldDown)
            await SettleAsync();
    }

    public override async Task OnWalkOffAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnWalkOffAsync(avatar, ct);

        // The tile left is told before the step is taken: who still stands on it is known once
        // the step is settled, on the next timer run.
        TimerSystem.Schedule(_ctx.ObjectId, 0, LookAgainAsync);
    }

    private Task SettleAsync()
    {
        if (!LookWhetherHeldDown())
            return ShowAsync(PressurePlateStates.RELEASED);

        ReleaseLater();

        return ShowAsync(PressurePlateStates.PRESSED);
    }

    /// <summary>
    /// Goes up once nobody holds it down, and looks again while somebody does: one who leaves the
    /// room from it, or has furni put under them, never steps off.
    /// </summary>
    protected virtual Task LookAgainAsync(CancellationToken ct)
    {
        if (!LookWhetherHeldDown())
            return ShowAsync(PressurePlateStates.RELEASED);

        ReleaseLater();

        return Task.CompletedTask;
    }

    private void ReleaseLater() =>
        TimerSystem.Schedule(_ctx.ObjectId, RoomConfig.AvatarTickMs, LookAgainAsync);

    private Task ShowAsync(int state) =>
        ShowsPressed && GetState() != state ? SetStateAsync(state) : Task.CompletedTask;
}
