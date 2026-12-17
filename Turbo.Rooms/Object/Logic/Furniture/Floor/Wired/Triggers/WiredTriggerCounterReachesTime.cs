using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>
/// Fires when one of the counters of its source (picked, or a selector's) reaches the configured
/// time; only the counters that count up tick. Params: whole
/// seconds, minutes and the half-second remainder, as the client splits its sliders.
/// </summary>
[RoomObjectLogic("wf_trg_clock_counter")]
public class WiredTriggerCounterReachesTime(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredTriggerLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredTriggerType.CLOCK_REACH_TIME;

    // This box takes only the counters that count up: a game timer counts a game down and never
    // reaches an elapsed time. Control Counter and Adjust Counter take every clock.
    // Only the slot that reads the picks refuses one that is not a counter: saved with the source on
    // a selector, the triggering furni or a signal, a picked chair is stored and the save succeeds;
    // on "picked furni" it is refused with require_counter_furni (official client capture 2026-12-14).
    protected override string? RefusePickInSlot(int slot, IRoomItem? item) =>
        item?.Logic is FurnitureCounterClockLogic ? null : WiredSaveErrors.REQUIRE_COUNTER_FURNI;

    public override List<Type> SupportedEventTypes { get; } = [typeof(WiredClockTickEvent)];

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredRangeParamRule(0, 59, 0), // seconds
            new WiredRangeParamRule(0, 99, 0), // minutes
            new WiredRangeParamRule(0, 1, 0), // half second
        ];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() =>
        [WiredSources.PickedFurni];

    public int GetTargetHalfSeconds() =>
        (GetIntParamOrDefault(1, 0) * 60 + GetIntParamOrDefault(0, 0)) * 2
        + GetIntParamOrDefault(2, 0);

    /// <summary>
    /// A box counting on its own picks turns other counters' ticks away here; one reading a
    /// selector's or a signal's furni is left to <see cref="CanTriggerAsync"/>, which asks the
    /// furni of the box's source.
    /// </summary>
    public override Task<bool> MatchesEventAsync(RoomEvent evt, CancellationToken ct) =>
        Task.FromResult(
            evt is WiredClockTickEvent tick
                && tick.IsCounted
                && tick.HalfSeconds == GetTargetHalfSeconds()
                && (!TakesOnlyPickedFurni() || GetStuffIds().Contains(tick.ObjectId))
        );

    public override Task<bool> CanTriggerAsync(IWiredProcessingContext ctx, CancellationToken ct) =>
        Task.FromResult(
            ctx.Event is WiredClockTickEvent tick
                && ctx.GetSelection(this).SelectedFurniIds.Contains(tick.ObjectId)
        );
}
