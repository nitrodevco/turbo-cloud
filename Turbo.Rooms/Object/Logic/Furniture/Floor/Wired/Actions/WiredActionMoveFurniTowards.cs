using System;
using System.Collections.Generic;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Move Furni Towards" (habbo-js 140 <c>UnknownDefaultActionType_0b1060</c>): each furni slides
/// so many tiles along the shortest way to its target (<see cref="WiredFurniPath"/>), onto it when
/// it can be put there and beside it when not. Params: whether the target is a user, and how many
/// tiles. Furni slot 0 moves; furni slot 1 or the users are the targets.
/// <para>
/// Official client capture 2026-12-23: of several targets each furni goes to one drawn anew every
/// firing. A user or a furni it cannot be put on is in the way and is gone round. A furni beside
/// its target stays and collides with nobody, and only a target it cannot reach is a move "Can
/// Perform Movements" fails on.
/// </para>
/// </summary>
[RoomObjectLogic("wf_act_move_furni_towards")]
public class WiredActionMoveFurniTowards(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredMoveActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_TARGETS_USER = 0;
    private const int PARAM_TILES = 1;

    private const int SLOT_MOVERS = 0;
    private const int SLOT_TARGET_FURNI = 1;
    private const int SLOT_TARGET_USERS = 0;

    private const int MAX_TILES = 100;

    public override int WiredCode => (int)WiredActionType.MOVE_FURNI_TOWARDS;

    // Every number is taken: 0 and -1 moved one tile and 101 all the way (official client capture
    // 2026-12-23).
    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredBoolParamRule(true) { NonZeroIsTrue = true },
            new WiredClampParamRule(1, MAX_TILES, 1),
        ];

    protected override int GetRequiredIntParamCount() => 0;

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() =>
        [
            WiredSources.FurniOrSecondary.DefaultingTo(WiredFurniSourceType.SelectedItems),
            WiredSources.FurniOrSecondary.DefaultingTo(WiredFurniSourceType.TriggeredItem),
        ];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    // A furni beside its target has got where it was going.
    protected override bool SucceedsWithoutMoving => true;

    protected override void PlanMoves(IWiredContext ctx, WiredMovePlan plan)
    {
        var targets = GetIntParamOrDefault(PARAM_TARGETS_USER, true)
            ? GetAvatars(WiredSlotSelection.ForUserSlot(this, ctx, SLOT_TARGET_USERS))
                .ConvertAll<Func<int>>(x => () => MapModule.TileOf(x))
            : GetFloorItems(WiredSlotSelection.ForSlot(this, ctx, SLOT_TARGET_FURNI))
                .ConvertAll<Func<int>>(x =>
                    () => MapModule.ToIdx(plan.Where(x).X, plan.Where(x).Y)
                );

        if (targets.Count == 0)
            return;

        foreach (
            var mover in GetFloorPicksInRandomOrder(
                WiredSlotSelection.ForSlot(this, ctx, SLOT_MOVERS)
            )
        )
            PlanMove(ctx, plan, mover, targets[Random.Shared.Next(targets.Count)]());
    }

    private void PlanMove(IWiredContext ctx, WiredMovePlan plan, IRoomFloorItem mover, int goal)
    {
        var from = plan.Where(mover);
        var enterable = new Dictionary<int, bool>();
        var path = WiredFurniPath.Find(
            MapModule,
            MapModule.ToIdx(from.X, from.Y),
            goal,
            FloorFootprint.Of(
                from.X,
                from.Y,
                from.Rotation,
                mover.Definition.Width,
                mover.Definition.Length
            ),
            CanEnter
        );

        if (path is null)
        {
            plan.Block();

            return;
        }

        if (path.Count > 0 && !CanEnter(path[^1]))
            path.RemoveAt(path.Count - 1);

        if (path.Count == 0)
            return;

        var tiles = GetIntParamOrDefault(PARAM_TILES, 1);
        var (x, y) = MapModule.GetTileXY(path[Math.Min(tiles, path.Count) - 1]);

        plan.Move(mover, x, y);

        bool CanEnter(int tileIdx)
        {
            if (enterable.TryGetValue(tileIdx, out var known))
                return known;

            var (tileX, tileY) = MapModule.GetTileXY(tileIdx);

            return enterable[tileIdx] =
                plan.CanMove(mover, tileX, tileY)
                && !IsBlockedByUser(ctx, mover, from, tileX, tileY, from.Rotation);
        }
    }
}
