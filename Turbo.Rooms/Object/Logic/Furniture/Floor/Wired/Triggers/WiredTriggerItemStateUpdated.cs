using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.RoomItem;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>
/// "Furni State Is Changed" (wf_trg_stuff_state in the hotel's furnidata): fires whatever changed
/// a picked furni's state, trigger code 20.
/// </summary>
[RoomObjectLogic("wf_trg_stuff_state")]
public class WiredTriggerItemStateUpdated(
    IGrainFactory grainFactory,
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
)
    : FurnitureWiredFurniEventTriggerLogic<RoomItemStateChangedEvent>(
        grainFactory,
        stuffDataFactory,
        ctx
    )
{
    public override int WiredCode => (int)WiredTriggerType.STATE_CHANGE;

    protected override bool AllowsWallFurni => true;

    /// <summary>
    /// The box remembers the states its picked furni were in when it was saved (or when "apply
    /// snapshot" was pressed): what "trigger for the current state" compares with.
    /// </summary>
    protected override bool KeepsFurniSnapshot => true;

    protected override bool KeepsWallSnapshot => true;

    /// <summary>
    /// The editor's "trigger for all states" (0, <c>wiredfurni.params.state_trigger.0</c>) or "for
    /// the current state" (1): only when a picked furni changes to the state it had in the box's
    /// snapshot, or a furni of a selector to the state a picked furni of its type had there.
    /// </summary>
    public override List<IWiredParamRule> GetIntParamRules() => [new WiredBoolParamRule(true)];

    public override async Task<bool> MatchesEventAsync(RoomEvent evt, CancellationToken ct)
    {
        if (!await base.MatchesEventAsync(evt, ct) || evt is not RoomItemStateChangedEvent changed)
            return false;

        if (!GetIntParamOrDefault(0, true))
            return true;

        return FurniModule.TryGetItem(changed.ObjectId.Value, out var item)
            && IsInSnapshotState(
                item,
                GetFurniSources()[0].Contains(WiredFurniSourceType.SelectedItems)
            );
    }

    protected override RoomObjectId GetFurniId(RoomItemStateChangedEvent evt) => evt.ObjectId;
}
