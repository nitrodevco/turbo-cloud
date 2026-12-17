using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>
/// A trigger that fires when something happens to one of the furni it picked: walked on or
/// off, clicked, used, changed state. The furni is the subject, so a box with none picked
/// never fires. The six boxes were written out in full and differed only in the event.
/// (The "bot reaches furni" trigger is not one of these: its subject is the bot, and picked
/// furni only narrow where it may arrive, so an empty pick there means anywhere.)
/// </summary>
public abstract class FurnitureWiredFurniEventTriggerLogic<TEvent>(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredTriggerLogic(stuffDataFactory, ctx), IWiredFurniEventTrigger
    where TEvent : RoomEvent
{
    // What the box had picked when it was loaded or saved, for FiresForFurniGone.
    private HashSet<int> _loadedPicks = [];

    public override List<Type> SupportedEventTypes { get; } = [typeof(TEvent)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() =>
        [WiredSources.PickedFurni];

    /// <summary>The furni the event happened to.</summary>
    protected abstract RoomObjectId GetFurniId(TEvent evt);

    /// <summary>
    /// Whether the event may be about a picked furni that has left the room since. The picks and
    /// the resolved selection lose it at once, so the box then goes by what it had picked when it
    /// was last loaded or saved.
    /// </summary>
    protected virtual bool FiresForFurniGone => false;

    protected override async Task FillInternalDataAsync(CancellationToken ct)
    {
        await base.FillInternalDataAsync(ct);

        if (FiresForFurniGone)
            _loadedPicks = [.. GetStuffIds(), .. GetStuffIds2()];
    }

    /// <summary>
    /// When the box takes its furni from its own picks, only an event about one of them.
    /// <see cref="CanTriggerAsync"/> asks the same of the resolved selection, which is then the
    /// picks and nothing else; asking it here as well keeps a walk onto any furni in the room
    /// from running the selectors, addons and conditions of every walk-on stack before being
    /// turned away. A box reading the selector pool is left to <see cref="CanTriggerAsync"/>,
    /// because the pool is only filled once the selectors have run.
    /// </summary>
    public override async Task<bool> MatchesEventAsync(RoomEvent evt, CancellationToken ct)
    {
        if (!await base.MatchesEventAsync(evt, ct) || evt is not TEvent furniEvt)
            return false;

        if (!TakesOnlyPickedFurni())
            return true;

        return IsPicked(GetFurniId(furniEvt));
    }

    public override Task<bool> CanTriggerAsync(IWiredProcessingContext ctx, CancellationToken ct) =>
        Task.FromResult(
            ctx.Event is TEvent evt
                && (
                    ctx.GetSelection(this).SelectedFurniIds.Contains(GetFurniId(evt).Value)
                    || (FiresForFurniGone && TakesOnlyPickedFurni() && IsPicked(GetFurniId(evt)))
                )
        );

    private bool IsPicked(RoomObjectId furniId) =>
        GetStuffIds().Contains(furniId.Value)
        || GetStuffIds2().Contains(furniId.Value)
        || _loadedPicks.Contains(furniId.Value);
}

/// <summary>
/// A trigger whose event names the furni it happened to: that furni alone is the triggering item,
/// not every furni the box picked.
/// </summary>
public interface IWiredFurniEventTrigger;
