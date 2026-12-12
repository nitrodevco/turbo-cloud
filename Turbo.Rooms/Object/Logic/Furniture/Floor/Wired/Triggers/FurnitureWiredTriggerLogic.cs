using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

public abstract class FurnitureWiredTriggerLogic(
    IGrainFactory grainFactory,
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredLogic(grainFactory, stuffDataFactory, ctx), IWiredTrigger
{
    public override WiredType WiredType => WiredType.Trigger;

    public virtual List<Type> SupportedEventTypes { get; } = [];

    public virtual Task<bool> MatchesEventAsync(RoomEvent evt, CancellationToken ct) =>
        Task.FromResult(SupportedEventTypes.Contains(evt.GetType()));

    public virtual Task<bool> CanTriggerAsync(IWiredProcessingContext ctx, CancellationToken ct) =>
        Task.FromResult(false);

    /// <summary>
    /// Whether every furni slot of the box reads its own pick lists and nothing else. Only then
    /// can <see cref="MatchesEventAsync"/> turn an event about another furni away: the furni of a
    /// selector or a signal are known once the stack's selectors have run, so a box reading
    /// those lets the event through and asks its resolved selection in
    /// <see cref="CanTriggerAsync"/>.
    /// </summary>
    protected bool TakesOnlyPickedFurni()
    {
        foreach (var slot in GetFurniSources())
        {
            foreach (var source in slot)
            {
                if (
                    source
                    is not (
                        WiredFurniSourceType.SelectedItems
                        or WiredFurniSourceType.SnapshotItems
                        or WiredFurniSourceType.SecondaryItems
                    )
                )
                    return false;
            }
        }

        return true;
    }
}
