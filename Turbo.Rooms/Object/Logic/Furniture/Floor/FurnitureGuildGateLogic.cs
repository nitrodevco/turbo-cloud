using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The group gate (<c>gld_gate</c>): group furni, badge and colours included, that only members
/// of the group it was bought for get through. Like the HC gate it is open to every walk's plan,
/// opens as a member steps in and shuts behind them (<see cref="SelfShuttingGate"/>), and anyone
/// else's walk stops in front of it and may not cut past its corner. Nobody is told why: the
/// client has a window for an HC gate and none for this one (<c>CustomUserNotificationType</c>).
/// Any member passes, whichever group they wear; room rights and staff ranks change nothing, and
/// pets and bots never pass. A gate of no group (bought before it was group furni) or of a
/// deleted one admits nobody. Its open state does not outlive the passing, so it is never stored,
/// and wired cannot change it.
/// </summary>
[RoomObjectLogic(GuildFurnitureLogicNames.GATE)]
public class FurnitureGuildGateLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureGuildCustomizedLogic(stuffDataFactory, ctx),
        IRoomPassageLogic
{
    private readonly SelfShuttingGate _gate = new(ctx);

    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override bool CanChangeState() => false;

    // Open to every walk's plan; the step onto it decides (Admits).
    public override bool CanWalk() => true;

    public bool Admits(IRoomAvatar avatar) =>
        avatar is IRoomPlayer player && player.GuildMemberships.Contains(GuildId);

    public Task TurnAwayAsync(IRoomAvatar avatar, CancellationToken ct) => Task.CompletedTask;

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        await _gate.StartShutAsync();

        await base.OnAttachAsync(ct);
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        _gate.OnPickedUp();

        return base.OnPickupAsync(ctx, ct);
    }

    public override async Task OnWalkOnAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOnAsync(ctx, ct);

        if (ctx.RoomObject is IRoomAvatar avatar && Admits(avatar))
            await _gate.OpenAsync();
    }

    public override async Task OnWalkOffAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOffAsync(ctx, ct);

        _gate.OnSteppedOff();
    }
}
