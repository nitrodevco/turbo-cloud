using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;

/// <summary>
/// Keeps the N entries of the selector pool a variable ranks first. Params: N (literal, or 1 when
/// the operand variable is used), sort mode (value or timestamps, ascending or descending),
/// operand mode, operand target. Variables: the sort key, then the operand supplying N.
/// Pool entries without the variable are dropped.
/// </summary>
public abstract class WiredAddonVariableFilter(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredAddonLogic(stuffDataFactory, ctx)
{
    protected abstract WiredVariableTargetType TargetType { get; }

    // The holders the operand variable is read on: one furni and one user slot (official client
    // capture of the filter add-ons' sources).
    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() =>
        [
            [
                WiredFurniSourceType.SelectedItems,
                WiredFurniSourceType.TriggeredItem,
                WiredFurniSourceType.SignalItems,
            ],
        ];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [
            [WiredPlayerSourceType.TriggeredUser, WiredPlayerSourceType.SignalUsers],
        ];

    public override int GetMaxVariableIds() => 2;

    // The sort variable and the amount's variable by position: the editor may write the same
    // variable in both (habbo-js addons/ObfDefaultAddonType_L1H.js readVariableIdsFromForm), and
    // a list without repeats dropped the second, so the amount fell back to 1.
    protected override bool HasPositionalVariableIds => true;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            // A fresh box keeps 10 on the official server (furni and users: defaults [10,0,0,1],
            // 2026-10-20T17-35-39-Open-wait, 2026-10-14T09-35-43-Open-wait).
            new WiredRangeParamRule(1, 1000, 10),
            new WiredEnumParamRule<WiredVariableSortType>(WiredVariableSortType.HighestValue),
            new WiredBoolParamRule(false),
            WiredRules.VariableTarget(WiredVariableTargetType.User),
        ];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        AllVariablesContext();

    public override Task<bool> MutatePolicyAsync(IWiredProcessingContext ctx, CancellationToken ct)
    {
        var variable = GetVariable(0);

        if (variable is null)
            return Task.FromResult(true);

        var isFurni = TargetType == WiredVariableTargetType.Furni;
        var pool = isFurni
            ? ctx.SelectorPool.SelectedFurniIds
            : ctx.SelectorPool.SelectedAvatarIds.Select(x => x.Value);
        var sort = GetIntParamOrDefault(1, WiredVariableSortType.HighestValue);
        var variableId = variable.GetVarSnapshot().VariableId;
        var keyed = new List<(int id, long key)>();

        foreach (var id in pool)
        {
            var key = new WiredVariableKey(variableId, TargetType, id);

            if (!variable.TryGetValue(key, out var value))
                continue;

            long sortKey = value;

            if (sort >= WiredVariableSortType.CreationOldestFirst)
            {
                if (!variable.TryGetTimestamps(key, out var created, out var updated))
                    continue;

                sortKey = sort >= WiredVariableSortType.UpdateOldestFirst ? updated : created;
            }

            keyed.Add((id, sortKey));
        }

        var descending =
            sort
            is WiredVariableSortType.HighestValue
                or WiredVariableSortType.CreationNewestFirst
                or WiredVariableSortType.UpdateNewestFirst;
        var ordered = descending ? keyed.OrderByDescending(x => x.key) : keyed.OrderBy(x => x.key);
        var keep = (int)Math.Max(0, ResolveCount(ctx));
        var picked = ordered.Take(keep).Select(x => x.id).ToHashSet();

        // The variable picks who stays; they stay in the selection's own order: amount 2 of the
        // highest and of the lowest both listed the two users alike, as the selector had (official
        // client capture 2026-10-24, two accounts, W4 lab addon.13.R1, 16-05-07 / 16-05-46).
        var kept = keyed.Select(x => x.id).Where(picked.Contains).ToList();

        if (isFurni)
        {
            ctx.SelectorPool.SelectedFurniIds.Clear();
            ctx.SelectorPool.SelectedFurniIds.UnionWith(kept);
        }
        else
        {
            ctx.SelectorPool.SelectedAvatarIds.Clear();
            ctx.SelectorPool.SelectedAvatarIds.UnionWith(kept.Select(RoomObjectId.Parse));
        }

        return Task.FromResult(true);
    }

    private long ResolveCount(IWiredProcessingContext ctx)
    {
        if (!GetIntParamOrDefault(2, false))
            return GetIntParamOrDefault(0, 10);

        var operand = GetVariable(1);

        if (operand is null)
            return 1;

        var targetType = GetTargetType(operand, 3);

        foreach (var targetId in GetTargetIds(targetType, GetMergedSelection(ctx, 0)))
        {
            if (ReadVariable(operand, targetType, targetId) is { } value)
                return value;
        }

        return 1;
    }
}
