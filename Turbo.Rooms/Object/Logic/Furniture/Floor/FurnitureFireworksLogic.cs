using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A firework (<see cref="FireworksFurniture"/>). It stands charged, a use launches it, and it is
/// charged again once the launch has played (<see cref="FireworksFurniture.LaunchOf"/>). A placed
/// or loaded firework is charged: the pixels that charged one are gone, and today's client has
/// neither the charge packet nor its dialog, so nothing could charge an empty one.
/// <para>
/// Anyone may launch one, as Sulake's furni data says of every firework (everyone-can-use). A
/// player with rights launches it from where they stand; anyone else is walked to a tile beside it
/// first, and it launches when they are there, as Arcturus does (its states were checked in Habbo
/// on 2021-01-03). A use while it is launching does nothing, and Toggle Furni State launches a
/// charged one and leaves one that is launching as it is, again as Arcturus does.
/// </para>
/// </summary>
[RoomObjectLogic(FireworksFurniture.LOGIC_NAME)]
public class FurnitureFireworksLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWalkToUseLogic(stuffDataFactory, ctx)
{
    /// <summary>When the launch under way has played, by the room's clock; null when none is.</summary>
    private long? _chargedAtMs;

    protected override int WalkTimeoutMs => RoomConfig.FireworksWalkTimeoutMs;

    protected override long? NextWorkAtMs => _chargedAtMs;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    public override bool ReportsOwnUse() => true;

    public override bool CanWiredToggle() => GetState() != FireworksFurniture.LAUNCHING;

    public override int GetNextToggleableState() => FireworksFurniture.LAUNCHING;

    public override int GetPrevToggleableState() => FireworksFurniture.LAUNCHING;

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (GetAvatar(ctx) is not { } avatar)
            return;

        if (await HasRightsAsync(ctx))
        {
            await UseFromTileAsync(ctx, avatar, ct);

            return;
        }

        await WalkToUseAsync(
            ctx,
            avatar,
            StandsBeside(avatar) ? [MapModule.ToIdx(avatar.X, avatar.Y)] : TilesBeside(avatar),
            ct
        );
    }

    /// <summary>Launches it unless it is launching already; the use counts either way.</summary>
    protected override async Task UseFromTileAsync(
        ActionContext ctx,
        IRoomAvatar avatar,
        CancellationToken ct
    )
    {
        var launched = GetState() != FireworksFurniture.LAUNCHING;

        if (launched)
            await SetStateAsync(FireworksFurniture.LAUNCHING);

        await ActionModule.ReportItemUsedAsync(ctx, _ctx.ObjectId, launched, ct);
    }

    /// <summary>
    /// A launch, whoever set it (a use, a wired toggle or a snapshot), is timed from when it
    /// starts; any other state ends it.
    /// </summary>
    public override Task OnStateChangedAsync(CancellationToken ct)
    {
        if (GetState() == FireworksFurniture.LAUNCHING)
        {
            _chargedAtMs =
                NowMs() + (long)FireworksFurniture.LaunchOf(_ctx.Definition).TotalMilliseconds;
            ScheduleTick();
        }
        else
            _chargedAtMs = null;

        return base.OnStateChangedAsync(ct);
    }

    protected override async Task<bool> TickMoreAsync(long nowMs, CancellationToken ct)
    {
        if (_chargedAtMs is { } chargedAtMs && nowMs >= chargedAtMs)
            await SetStateAsync(FireworksFurniture.CHARGED);

        return false;
    }

    public override Task OnAttachAsync(CancellationToken ct)
    {
        Charge();

        return base.OnAttachAsync(ct);
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        Charge();

        return base.OnPickupAsync(ctx, ct);
    }

    /// <summary>Stores it charged, telling no one: it is placed, loaded or picked up.</summary>
    private void Charge()
    {
        _chargedAtMs = null;

        if (GetState() != FireworksFurniture.CHARGED)
            StoreState(FireworksFurniture.CHARGED.ToString());
    }
}
