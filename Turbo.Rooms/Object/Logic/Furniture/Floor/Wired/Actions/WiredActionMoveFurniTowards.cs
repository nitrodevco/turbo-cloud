using System;
using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Move Furni Towards" (habbo-js 140 <c>UnknownDefaultActionType_0b1060</c>): each furni goes so
/// many tiles along the shortest way to the target, "using the default Habbo pathfinding
/// algorithm". Params: whether the target is a user, and how many tiles. Furni slot 0 moves;
/// furni slot 1 or the users are the target, its first.
/// <para>
/// Inferences: the way may go diagonally, past nothing a wired move could not put the furni on;
/// users are in the way; a furni next to the user it goes to has run into them, as Chase has.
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

    // A step's cost by the way it goes, the usual ten and fourteen.
    private const int STRAIGHT_COST = 10;
    private const int DIAGONAL_COST = 14;
    private const int DIRECTIONS = 8;

    public override int WiredCode => (int)WiredActionType.MOVE_FURNI_TOWARDS;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredBoolParamRule(true), new WiredRangeParamRule(1, MAX_TILES, 1)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() =>
        [WiredSources.Furni, WiredSources.SecondaryFurni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    // Running into the user it was going to is what it was for, as it is for Chase.
    protected override bool SucceedsWithoutMoving => true;

    protected override void PlanMoves(IWiredContext ctx, WiredMovePlan plan)
    {
        var targetsUser = GetIntParamOrDefault(PARAM_TARGETS_USER, true);
        var user = targetsUser
            ? GetAvatars(WiredSlotSelection.ForUserSlot(this, ctx, SLOT_TARGET_USERS))
                .FirstOrDefault()
            : null;
        var furni = targetsUser
            ? null
            : GetFloorItems(WiredSlotSelection.ForSlot(this, ctx, SLOT_TARGET_FURNI))
                .FirstOrDefault();

        if (user is null && furni is null)
            return;

        foreach (
            var mover in GetFloorPicksInRandomOrder(
                WiredSlotSelection.ForSlot(this, ctx, SLOT_MOVERS)
            )
        )
        {
            if (mover.ObjectId == furni?.ObjectId)
                continue;

            var (x, y) = furni is null
                ? (user!.X, user.Y)
                : (plan.Where(furni).X, plan.Where(furni).Y);

            Step(ctx, plan, mover, MapModule.ToIdx(x, y), user);
        }
    }

    private void Step(
        IWiredContext ctx,
        WiredMovePlan plan,
        IRoomFloorItem mover,
        int goal,
        IRoomAvatar? user
    )
    {
        var from = plan.Where(mover);
        var start = MapModule.ToIdx(from.X, from.Y);

        if (start == goal)
            return;

        var enterable = new Dictionary<int, bool>();
        var path = FindPath(start, goal, CanEnter);

        var isNextToGoal = path.Count == 1;

        // The goal is a tile the way leads to, not always one the furni fits on: it stops before
        // a furni or a user in it.
        if (path.Count > 0 && !CanEnter(goal))
            path.RemoveAt(path.Count - 1);

        if (path.Count == 0)
        {
            if (user is not null && isNextToGoal)
                plan.Then(() => PublishCollision(mover, user));
            else
                plan.Block();

            return;
        }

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

    /// <summary>
    /// The cheapest way from one tile to another, the first step first; empty when there is none.
    /// The goal itself is always taken as reachable.
    /// </summary>
    private List<int> FindPath(int start, int goal, Func<int, bool> canEnter)
    {
        var map = MapModule;
        var cameFrom = new Dictionary<int, int>();
        var costs = new Dictionary<int, int> { [start] = 0 };
        var open = new PriorityQueue<int, int>();
        var closed = new HashSet<int>();

        open.Enqueue(start, 0);

        while (open.TryDequeue(out var current, out _))
        {
            if (current == goal)
            {
                var path = new List<int>();

                for (var tile = goal; tile != start; tile = cameFrom[tile])
                    path.Add(tile);

                path.Reverse();

                return path;
            }

            if (!closed.Add(current))
                continue;

            for (var direction = 0; direction < DIRECTIONS; direction++)
            {
                if (
                    !map.TryGetTileInFront(current, (Rotation)direction, out var next)
                    || closed.Contains(next)
                    || (next != goal && !canEnter(next))
                )
                    continue;

                var cost =
                    costs[current]
                    + (map.IsDiagonal(current, next) ? DIAGONAL_COST : STRAIGHT_COST);

                if (costs.TryGetValue(next, out var known) && known <= cost)
                    continue;

                costs[next] = cost;
                cameFrom[next] = current;
                open.Enqueue(next, cost + AtLeast(next));
            }
        }

        return [];

        // What the rest of the way costs with nothing in it: never more than it will.
        int AtLeast(int tile)
        {
            var (x, y) = map.GetTileXY(tile);
            var (goalX, goalY) = map.GetTileXY(goal);
            var dx = Math.Abs(x - goalX);
            var dy = Math.Abs(y - goalY);

            return (STRAIGHT_COST * Math.Max(dx, dy))
                + ((DIAGONAL_COST - STRAIGHT_COST) * Math.Min(dx, dy));
        }
    }
}
