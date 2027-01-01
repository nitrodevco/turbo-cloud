using System;
using System.Collections.Generic;
using Turbo.Primitives.Rooms;
using Turbo.Rooms.Grains.Modules;

namespace Turbo.Rooms.Wired;

/// <summary>
/// The way "Move Furni Towards" takes. It is the cheapest one, and among those a way whose last
/// step is a straight one, then at every step the tile nearest the goal as the crow flies. A
/// diagonal step needs one of the two tiles beside it free, but the last one needs neither. It
/// leads onto the goal, or for a furni that cannot be put there to where any of its tiles would
/// be on it.
/// <para>
/// Worked out from recordings (official client capture 2026-12-23): it gives the tile Habbo's
/// furni went to in 168 of 170: open ground, obstacles, furni of 2x1 and 2x2 tiles, a goal that takes
/// furni and one that does not. In the two it misses Habbo's way is as long and goes round another
/// side (<c>docs/wired-build-140.md</c>).
/// </para>
/// </summary>
internal static class WiredFurniPath
{
    private const int STRAIGHT_COST = 100;
    private const int DIAGONAL_COST = 140;

    // Settles ways of one length only: two lengths differ by twenty at least.
    private const int DIAGONAL_ARRIVAL_COST = DIAGONAL_COST + 1;

    /// <summary>
    /// The tiles a furni of <paramref name="size"/> tiles goes through from
    /// <paramref name="start"/> to <paramref name="goal"/>, the last one whether it can be entered
    /// or not. Empty when it is there already, null when there is no way.
    /// </summary>
    public static List<int>? Find(
        RoomMapModule map,
        int start,
        int goal,
        FloorFootprint size,
        Func<int, bool> canEnter
    )
    {
        var arrivals = GetArrivals(map, goal, size, canEnter);

        if (arrivals.Contains(start))
            return [];

        var costs = GetCosts(map, start, arrivals, canEnter);

        if (!costs.ContainsKey(start))
            return null;

        var path = new List<int>();

        for (var tile = start; !arrivals.Contains(tile); )
        {
            var next = -1;
            var nearest = int.MaxValue;

            foreach (var (to, isDiagonal) in GetSteps(map, tile))
            {
                var isArrival = arrivals.Contains(to);

                if (
                    !costs.TryGetValue(to, out var cost)
                    || cost + GetStepCost(isDiagonal, isArrival) != costs[tile]
                    || (isDiagonal && !isArrival && !CanPassCorner(map, tile, to, canEnter))
                )
                    continue;

                var dx = map.GetX(to) - map.GetX(goal);
                var dy = map.GetY(to) - map.GetY(goal);
                var distance = (dx * dx) + (dy * dy) + (isDiagonal ? 1 : 0);

                if (distance < nearest)
                    (next, nearest) = (to, distance);
            }

            path.Add(next);
            tile = next;
        }

        return path;
    }

    /// <summary>
    /// The goal, and wherever else the furni would have one of its tiles on it but cannot be put.
    /// </summary>
    private static HashSet<int> GetArrivals(
        RoomMapModule map,
        int goal,
        FloorFootprint size,
        Func<int, bool> canEnter
    )
    {
        var (goalX, goalY) = map.GetTileXY(goal);
        var arrivals = new HashSet<int> { goal };

        for (var x = goalX - size.Width + 1; x <= goalX; x++)
        for (var y = goalY - size.Length + 1; y <= goalY; y++)
            if (map.InBounds(x, y) && !canEnter(map.ToIdx(x, y)))
                arrivals.Add(map.ToIdx(x, y));

        return arrivals;
    }

    /// <summary>
    /// What the rest of the way costs from each tile a cheapest way from the start may take,
    /// searched from the goal; without the start when no way leads there.
    /// </summary>
    private static Dictionary<int, int> GetCosts(
        RoomMapModule map,
        int start,
        HashSet<int> arrivals,
        Func<int, bool> canEnter
    )
    {
        var costs = new Dictionary<int, int>();
        var open = new PriorityQueue<int, int>();
        var closed = new HashSet<int>();

        foreach (var arrival in arrivals)
        {
            costs[arrival] = 0;
            open.Enqueue(arrival, GetLeastCost(map, arrival, start));
        }

        // Past the start's own cost no tile is on a cheapest way.
        while (
            open.TryDequeue(out var tile, out var least)
            && (!closed.Contains(start) || least <= costs[start])
        )
        {
            if (!closed.Add(tile))
                continue;

            var isArrival = arrivals.Contains(tile);

            foreach (var (from, isDiagonal) in GetSteps(map, tile))
            {
                if (
                    arrivals.Contains(from)
                    || (from != start && !canEnter(from))
                    || (isDiagonal && !isArrival && !CanPassCorner(map, from, tile, canEnter))
                )
                    continue;

                var cost = costs[tile] + GetStepCost(isDiagonal, isArrival);

                if (costs.TryGetValue(from, out var known) && known <= cost)
                    continue;

                costs[from] = cost;
                open.Enqueue(from, cost + GetLeastCost(map, from, start));
            }
        }

        return costs;
    }

    /// <summary>The tiles around one, from the west and the north: of two as good the first is taken.</summary>
    private static IEnumerable<(int Tile, bool IsDiagonal)> GetSteps(RoomMapModule map, int tile)
    {
        var (x, y) = map.GetTileXY(tile);

        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
            if ((dx != 0 || dy != 0) && map.InBounds(x + dx, y + dy))
                yield return (map.ToIdx(x + dx, y + dy), dx != 0 && dy != 0);
    }

    private static bool CanPassCorner(
        RoomMapModule map,
        int from,
        int to,
        Func<int, bool> canEnter
    ) =>
        canEnter(map.ToIdx(map.GetX(to), map.GetY(from)))
        || canEnter(map.ToIdx(map.GetX(from), map.GetY(to)));

    private static int GetStepCost(bool isDiagonal, bool isArrival) =>
        !isDiagonal ? STRAIGHT_COST
        : isArrival ? DIAGONAL_ARRIVAL_COST
        : DIAGONAL_COST;

    /// <summary>What a way between two tiles costs with nothing in it: never more than it will.</summary>
    private static int GetLeastCost(RoomMapModule map, int from, int to)
    {
        var dx = Math.Abs(map.GetX(from) - map.GetX(to));
        var dy = Math.Abs(map.GetY(from) - map.GetY(to));

        return (STRAIGHT_COST * Math.Max(dx, dy))
            + ((DIAGONAL_COST - STRAIGHT_COST) * Math.Min(dx, dy));
    }
}
