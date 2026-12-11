using System;
using System.Collections.Generic;
using System.Linq;
using Orleans;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>
/// True when the picked furni stand as they did when the box was saved. The four params choose
/// which aspects count: state, direction, position, altitude. Furni from a trigger, a selector or
/// a signal are compared by type, with the picked furni of their own type.
/// </summary>
[RoomObjectLogic("wf_cnd_match_snapshot")]
public class WiredConditionItemMatches(
    IGrainFactory grainFactory,
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(grainFactory, stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.STATES_MATCH;

    protected override bool AllowsWallFurni => true;

    /// <summary>
    /// "All of the furni match" (0) or "any of the furni match" (1); Habbo opens the box and its
    /// negative twin with quantifierType 1 (official client capture of codes 0 and 13).
    /// </summary>
    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Furni;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredBoolParamRule(false), // state
            new WiredBoolParamRule(false), // direction
            new WiredBoolParamRule(false), // position
            new WiredBoolParamRule(false), // altitude
        ];

    // The furni compared with their snapshot: the picked ones by default, or the triggering,
    // selector or signal furni among them (official client capture of the box's sources,
    // [0,100,200,201] default 100).
    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    protected override bool KeepsFurniSnapshot => true;

    // A picked wall item is compared as a floor furni is (inference: Match Snapshot, the box
    // this one answers for, restores a wall item's state, place and side).
    protected override bool KeepsWallSnapshot => true;

    // The snapshot in the editor's text, the parts this box leaves out as "N" (official client
    // capture 2026-10-24).
    protected override string GetEditorStringParam() =>
        FormatFurniSnapshot(
            GetIntParamOrDefault(0, false),
            GetIntParamOrDefault(1, false),
            GetIntParamOrDefault(2, false),
            GetIntParamOrDefault(3, false)
        );

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var checkState = GetIntParamOrDefault(0, false);
        var checkRotation = GetIntParamOrDefault(1, false);
        var checkPosition = GetIntParamOrDefault(2, false);
        var checkAltitude = GetIntParamOrDefault(3, false);

        bool Matches(IRoomFloorItem item, WiredFurniSnapshotEntry entry) =>
            (!checkState || item.Logic.GetState() == entry.State)
            && (!checkRotation || (int)item.Rotation == entry.Rotation)
            && (!checkPosition || (item.X == entry.X && item.Y == entry.Y))
            && (!checkAltitude || item.Z.ToInt() == entry.Z);

        // A wall item's position is its wall tile and how far along the wall it hangs; its
        // altitude is its height on the wall.
        bool WallMatches(IRoomWallItem item, WiredWallSnapshotEntry entry) =>
            EntryOf(item) is var now
            && (!checkState || now.State == entry.State)
            && (!checkRotation || now.Rotation == entry.Rotation)
            && (
                !checkPosition
                || (now.X == entry.X && now.Y == entry.Y && now.WallOffset == entry.WallOffset)
            )
            && (!checkAltitude || now.Height == entry.Height);

        // With nothing to compare "all match" holds and "any matches" does not: saved with no
        // picks, quantifier all, it held (official client capture 2026-10-24, wired matrix
        // condition.0.R3, 2/2; "any" and the slot sources inferred from the other quantified
        // conditions).
        var selection = WiredSlotSelection.ForSlot(this, ctx, 0);
        var ownEntries = GetFurniSources()[0].Contains(WiredFurniSourceType.SelectedItems);

        return Quantify(
            Compare(
                    GetFloorItems(selection),
                    ownEntries,
                    GetFurniSnapshot(),
                    GetFurniSnapshotByDefinition(),
                    Matches
                )
                .Concat(
                    Compare(
                        GetWallItems(selection),
                        ownEntries,
                        GetWallSnapshot(),
                        GetWallSnapshotByDefinition(),
                        WallMatches
                    )
                ),
            QuantifierRequiresAll
        );
    }

    /// <summary>
    /// One answer per furni compared. A picked furni, when the box takes the furni it picked
    /// (<paramref name="ownEntries"/>), is held to its own entry, and one no longer in the room
    /// does not match. Any other furni is held to the picked furni of its type and matches when
    /// it stands as any of them was saved; a furni of a type nobody picked has nothing to be
    /// compared with and is left out.
    /// </summary>
    private IEnumerable<bool> Compare<TItem, TEntry>(
        List<TItem> items,
        bool ownEntries,
        Dictionary<int, TEntry> snapshot,
        Dictionary<int, List<TEntry>> byDefinition,
        Func<TItem, TEntry, bool> matches
    )
        where TItem : IRoomItem
    {
        foreach (var item in items)
        {
            if (ownEntries && snapshot.TryGetValue(item.ObjectId, out var own))
                yield return matches(item, own);
            else if (byDefinition.TryGetValue(item.Definition.Id, out var options))
                yield return options.Exists(x => matches(item, x));
        }

        if (!ownEntries)
            yield break;

        foreach (var itemId in snapshot.Keys)
        {
            if (!FurniModule.TryGetItem(itemId, out _))
                yield return false;
        }
    }
}
