using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// What a wired editor that draws virtual stacks needs to show them at work: a count of each
/// virtual item's flashes (nobody is sent the state a box that stands nowhere flips), and a run
/// of one trigger's stack on demand.
/// </summary>
public sealed partial class RoomWiredSystem
{
    // Bounded by the room's virtual items: an entry goes when its item does.
    private readonly Dictionary<RoomObjectId, int> _virtualActivations = [];

    /// <summary>Every virtual item that has flashed since the room loaded, with how often.</summary>
    public ImmutableArray<WiredActivitySnapshot> GetVirtualActivity() =>
        [
            .. _virtualActivations.Select(entry => new WiredActivitySnapshot
            {
                ItemId = entry.Key.Value,
                Count = entry.Value,
            }),
        ];

    private void CountVirtualActivation(RoomObjectId itemId) =>
        _virtualActivations[itemId] = _virtualActivations.GetValueOrDefault(itemId) + 1;

    /// <summary>
    /// Queues a run of the stack <paramref name="triggerId"/> stands on for the next wired tick,
    /// as though that trigger had fired for the caller. False when the item is no trigger or the
    /// event queue is full.
    /// </summary>
    public bool QueueTestRun(ActionContext ctx, RoomObjectId triggerId) =>
        FurniModule.TryGetFloorItemAnywhere(triggerId, out var item)
        && item.Logic is IWiredTrigger
        && QueueEvent(
            new WiredTestRunEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ctx,
                TriggerId = triggerId,
            }
        );

    private async Task ProcessTestRunAsync(WiredTestRunEvent test, long now, CancellationToken ct)
    {
        if (
            _disabledBy.Count > 0
            || !FurniModule.TryGetFloorItemAnywhere(test.TriggerId, out var item)
            || item.Logic is not IWiredTrigger trigger
            || _stacksById.Values.FirstOrDefault(stack => stack.Triggers.Contains(trigger))
                is not { } stack
        )
            return;

        var ctx = await CreateFiringContextAsync(trigger, test, stack, dryRun: false, ct);

        await RunStackAsync(ctx, now, calledByStack: false, ct);
    }
}
