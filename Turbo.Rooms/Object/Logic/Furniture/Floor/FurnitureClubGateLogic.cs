using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The HC Gate (<c>vip_gate</c>, "Only HCs can enter"): only Habbo Club members get through.
/// The client draws it as a two-state gate (<see cref="GateStates"/>: bars across, bars drawn
/// back), so it opens as a member steps in and shuts again once nobody stands in it,
/// <see cref="GateStates.CLOSE_DELAY"/> after they step off or leave the room from it. A walk is
/// planned through it as through any open tile, and anyone else's stops in front of it with
/// <see cref="CustomUserNotificationType.VipGate"/> ("To get through this gate you need to be a
/// member of Habbo HC!"), and may not cut past its corner either; room rights change nothing,
/// and pets and bots never pass. Nobody is
/// offered a use (its policy is <see cref="FurnitureUsageType.Nobody"/>), but the client sends a
/// double-click anyway, and a player who is not a member is told the same; for a member it does
/// nothing, so wired's Furni Is Used does not fire. Its open state does not outlive the passing,
/// so it is never stored, and wired cannot change it.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureClubGateLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx),
        IRoomPassageLogic
{
    /// <summary>Its classname, which the gamedata import gives a new definition of it as its logic.</summary>
    public const string LOGIC_NAME = "vip_gate";

    private static int CloseDelayMs => (int)GateStates.CLOSE_DELAY.TotalMilliseconds;

    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    // Every player's double-click reaches it, so that one who is not a member is told why.
    public override Task<bool> CanUseAsync(ActionContext ctx) => Task.FromResult(true);

    public override bool ReportsOwnUse() => true;

    public override bool CanChangeState() => false;

    // Open to every walk's plan; the step onto it decides (Admits).
    public override bool CanWalk() => true;

    public bool Admits(IRoomAvatar avatar) =>
        avatar is IRoomPlayer player && player.HasHabboClubAt(UtcNow);

    public Task TurnAwayAsync(IRoomAvatar avatar, CancellationToken ct) =>
        avatar is IRoomPlayer player ? RefuseAsync(player, ct) : Task.CompletedTask;

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        // Nobody is passing through one that has just been placed or loaded.
        if (GetState() != GateStates.CLOSED)
            await SetStateAsync(GateStates.CLOSED, refresh: false);

        await base.OnAttachAsync(ct);
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);

        return base.OnPickupAsync(ctx, ct);
    }

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        GetAvatar(ctx) is IRoomPlayer player && !Admits(player)
            ? RefuseAsync(player, ct)
            : Task.CompletedTask;

    public override async Task OnWalkOnAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOnAsync(ctx, ct);

        if (ctx.RoomObject is not IRoomAvatar avatar || !Admits(avatar))
            return;

        // A member steps in: it opens, and shuts once nobody stands in it. That is set now, not
        // only when they step off, since one who leaves the room from it never steps off.
        TimerSystem.Schedule(_ctx.ObjectId, CloseDelayMs, CloseAsync);

        if (GetState() != GateStates.OPEN)
            await SetStateAsync(GateStates.OPEN);
    }

    public override async Task OnWalkOffAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOffAsync(ctx, ct);

        if (GetState() == GateStates.OPEN)
            TimerSystem.Schedule(_ctx.ObjectId, CloseDelayMs, CloseAsync);
    }

    private async Task CloseAsync(CancellationToken ct)
    {
        // Never on top of someone still in it; try again shortly.
        if (IsStoodOn())
        {
            TimerSystem.Schedule(_ctx.ObjectId, CloseDelayMs, CloseAsync);

            return;
        }

        if (GetState() != GateStates.CLOSED)
            await SetStateAsync(GateStates.CLOSED);
    }

    private Task RefuseAsync(IRoomPlayer player, CancellationToken ct) =>
        GrainFactory.SendComposerToPlayerAsync(
            player.PlayerId,
            new CustomUserNotificationMessageComposer { Code = CustomUserNotificationType.VipGate },
            ct
        );
}
