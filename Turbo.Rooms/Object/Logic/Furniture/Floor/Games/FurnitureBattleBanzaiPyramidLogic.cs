using System;
using System.Globalization;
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

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// The Banzai pyramid (<c>bb_pyramid</c>) and the Freeze geyser (<c>es_geysir</c>, the same furni
/// under another look): a gate nobody opens. It is closed at 0 and open, and walkable, at 1, and
/// changes by itself, whether a game runs or not. How long it stays as it is comes from its
/// definition's <c>customparams</c>, "10,8,20,12" for both in Habbo's furni data: the least it
/// stays open, the least it stays closed, and how much longer than that each may last, counted
/// in avatar ticks (half seconds). So it is open 5 to 15 seconds and closed 4 to 10, every half
/// second of those as likely as another (official client capture 2026-12-13, four pyramids and
/// two geysers over ten minutes: 202 open times of 10 to 30 ticks, 204 closed of 8 to 20).
/// <para>
/// One just placed is open. It never closes on someone standing in it: it stays open, however
/// long they stand (185 seconds in the capture), and closes on the tick they start to step off.
/// </para>
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureBattleBanzaiPyramidLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureGateLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "battlebanzai_pyramid";
    public const string CLASSNAME = "bb_pyramid";
    public const string GEYSER_CLASSNAME = "es_geysir";

    // The fields of the custom params, and Habbo's for a definition that lists none.
    private const int OPEN_LEAST = 0;
    private const int CLOSED_LEAST = 1;
    private const int OPEN_SPREAD = 2;
    private const int CLOSED_SPREAD = 3;
    private static readonly int[] _habboTicks = [10, 8, 20, 12];

    private int[]? _ticks;

    // Its time came with someone standing in it: it changes as soon as they are gone.
    private bool _overdue;

    // It changes all the time: what it shows is not worth a write.
    protected override StuffPersistanceType _stuffPersistanceType =>
        StuffPersistanceType.RoomActive;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        Task.CompletedTask;

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        await base.OnAttachAsync(ct);

        Schedule();
    }

    public override async Task OnPlaceAsync(ActionContext ctx, CancellationToken ct)
    {
        await base.OnPlaceAsync(ctx, ct);

        if (GetState() != GateStates.OPEN)
            await SetStateAsync(GateStates.OPEN);

        Schedule();
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);

        return base.OnPickupAsync(ctx, ct);
    }

    public override async Task OnWalkOffAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOffAsync(ctx, ct);

        // The avatar is off the tile once this returns, so the timer's next pass finds it free.
        if (_overdue)
            TimerSystem.Schedule(_ctx.ObjectId, 0, TickAsync);
    }

    /// <summary>The four numbers of the custom params, or Habbo's when it does not list four.</summary>
    private int[] Ticks => _ticks ??= ReadTicks();

    private int[] ReadTicks()
    {
        var fields = (_ctx.Definition.CustomParams ?? string.Empty).Split(',');

        if (fields.Length != _habboTicks.Length)
            return _habboTicks;

        var ticks = new int[fields.Length];

        for (var i = 0; i < fields.Length; i++)
        {
            if (
                !int.TryParse(
                    fields[i].Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out ticks[i]
                )
            )
                return _habboTicks;
        }

        return ticks;
    }

    /// <summary>Sets the time it stays as it is now.</summary>
    private void Schedule()
    {
        var open = GetState() == GateStates.OPEN;
        var ticks =
            Ticks[open ? OPEN_LEAST : CLOSED_LEAST]
            + Random.Shared.Next(Ticks[open ? OPEN_SPREAD : CLOSED_SPREAD] + 1);

        _overdue = false;
        TimerSystem.Schedule(
            _ctx.ObjectId,
            Math.Max(1, ticks) * RoomConfig.AvatarTickMs,
            TickAsync
        );
    }

    private async Task TickAsync(CancellationToken ct)
    {
        if (!CanChangeState())
        {
            // Someone who leaves without a step (the room, a teleport) tells no furni: look again.
            _overdue = true;
            TimerSystem.Schedule(_ctx.ObjectId, RoomConfig.AvatarTickMs, TickAsync);

            return;
        }

        await SetStateAsync(GetState() == GateStates.OPEN ? GateStates.CLOSED : GateStates.OPEN);

        Schedule();
    }
}
