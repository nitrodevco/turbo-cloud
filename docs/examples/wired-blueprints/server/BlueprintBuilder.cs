using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace WiredBlueprints;

/// <summary>
/// What a build left: the blueprint with the items it now stands on, and why it could not be
/// built as drawn when it could not.
/// </summary>
public sealed record BlueprintBuild(BlueprintGraph Graph, List<BlueprintError> Errors)
{
    public bool IsBuilt => Errors.Count == 0;
}

/// <summary>
/// Builds a blueprint in a room: gives every node its virtual item, compiles the graph
/// (<see cref="BlueprintCompiler"/>), stands the items on the stacks of the plan, takes out what
/// the last build made and this one does not need, and saves on each box what its wires say.
/// <para>
/// Nodes get their items before the graph is compiled, because a box's settings live in its item
/// and are set through the wired editor: a node must be there to be set up, whether or not the
/// graph compiles yet. When it does not, the stacks stay as the last good build left them.
/// </para>
/// A build only ever moves or removes items the blueprint itself made
/// (<see cref="BlueprintGraph.Owned"/>): two blueprints, and wired placed by hand, share a room.
/// </summary>
public static class BlueprintBuilder
{
    /// <summary>The error of a build the room let nothing of happen in.</summary>
    public const string REFUSED = "room.refused";

    private sealed record Standing(int StackId, int Position, WiredType WiredType);

    /// <summary>
    /// Takes everything the blueprint built out of the room. What the room would not give up
    /// stays the blueprint's, so it can be tried again.
    /// </summary>
    public static async Task<BlueprintBuild> DemolishAsync(
        BlueprintGraph graph,
        IBlueprintRoom room,
        CancellationToken ct
    )
    {
        if (await StandingAsync(room, ct).ConfigureAwait(false) is not { } standing)
            return new BlueprintBuild(graph, [Refusal()]);

        var left = new List<int>();

        foreach (var itemId in graph.Owned.Where(standing.ContainsKey))
        {
            if (!await room.RemoveAsync(itemId, ct).ConfigureAwait(false))
                left.Add(itemId);
        }

        return new BlueprintBuild(
            graph with
            {
                Owned = left,
            },
            left.Count == 0
                ? []
                :
                [
                    new BlueprintError(
                        string.Empty,
                        "room.kept",
                        "The room kept some of what this blueprint built."
                    ),
                ]
        );
    }

    private static BlueprintError Refusal() =>
        new(string.Empty, REFUSED, "You may not build virtual wired in this room.");

    public static async Task<BlueprintBuild> BuildAsync(
        BlueprintGraph graph,
        IBlueprintRoom room,
        CancellationToken ct
    )
    {
        var errors = new List<BlueprintError>();

        if (await StandingAsync(room, ct).ConfigureAwait(false) is not { } standing)
        {
            errors.Add(Refusal());

            return new BlueprintBuild(graph, errors);
        }

        var owned = graph.Owned.Where(standing.ContainsKey).ToHashSet();
        var nodes = new List<BlueprintNode>(graph.Nodes.Count);
        var made = false;

        foreach (var node in graph.Nodes)
        {
            if (node.Kind == BlueprintNodeKind.Pick || standing.ContainsKey(node.ItemId))
            {
                nodes.Add(node);

                continue;
            }

            var item = string.IsNullOrWhiteSpace(node.Type)
                ? null
                : await room.AddAsync(node.Type, ct).ConfigureAwait(false);

            if (item is null)
                errors.Add(
                    new BlueprintError(
                        node.Id,
                        "node.refused",
                        $"The room did not take '{node.Type}' as virtual wired."
                    )
                );
            else
            {
                owned.Add(item.ItemId);
                made = true;
            }

            nodes.Add(node with { ItemId = item?.ItemId ?? 0 });
        }

        graph = graph with { Nodes = nodes, Owned = [.. owned.Order()] };

        if (errors.Count > 0)
            return new BlueprintBuild(graph, errors);

        if (made)
            standing = await StandingAsync(room, ct).ConfigureAwait(false) ?? standing;

        var kinds = nodes
            .Where(x => x.Kind == BlueprintNodeKind.Box && standing.ContainsKey(x.ItemId))
            .ToDictionary(x => x.Id, x => standing[x.ItemId].WiredType);
        var plan = BlueprintCompiler.Compile(graph, kinds);

        if (!plan.IsValid)
            return new BlueprintBuild(graph, plan.Errors);

        // The boxes the plan makes itself, found again by what they are for.
        var items = nodes.Where(x => x.ItemId != 0).ToDictionary(x => x.Id, x => x.ItemId);
        var generated = new Dictionary<string, int>();

        made = false;

        foreach (var box in plan.Stacks.SelectMany(x => x.Boxes).Where(x => x.NodeId is null))
        {
            if (
                graph.Generated.TryGetValue(box.Key, out var itemId) && standing.ContainsKey(itemId)
            )
            {
                items[box.Key] = generated[box.Key] = itemId;

                continue;
            }

            if (await room.AddAsync(box.Type, ct).ConfigureAwait(false) is not { } item)
            {
                errors.Add(
                    new BlueprintError(
                        box.ErrorNodeId,
                        "join.refused",
                        $"The room did not take the '{box.Type}' that joins this node to the flow before it."
                    )
                );

                continue;
            }

            items[box.Key] = generated[box.Key] = item.ItemId;
            owned.Add(item.ItemId);
            made = true;
        }

        graph = graph with { Generated = generated, Owned = [.. owned.Order()] };

        if (errors.Count > 0)
            return new BlueprintBuild(graph, errors);

        if (made)
            standing = await StandingAsync(room, ct).ConfigureAwait(false) ?? standing;

        standing = await ArrangeAsync(plan, items, standing, room, errors, ct)
            .ConfigureAwait(false);

        var kept = plan.Stacks.SelectMany(x => x.Boxes).Select(x => items[x.Key]).ToHashSet();

        foreach (var itemId in owned.Where(x => !kept.Contains(x)).ToList())
        {
            if (await room.RemoveAsync(itemId, ct).ConfigureAwait(false))
                owned.Remove(itemId);
        }

        foreach (var stack in plan.Stacks)
        {
            foreach (var box in stack.Boxes)
                await WireAsync(stack, box, items, room, errors, ct).ConfigureAwait(false);
        }

        return new BlueprintBuild(graph with { Owned = [.. owned.Order()] }, errors);
    }

    private static async Task<Dictionary<int, Standing>?> StandingAsync(
        IBlueprintRoom room,
        CancellationToken ct
    )
    {
        if (await room.StacksAsync(ct).ConfigureAwait(false) is not { } stacks)
            return null;

        var standing = new Dictionary<int, Standing>();

        foreach (var stack in stacks.Where(x => x.IsVirtual))
        {
            foreach (var item in stack.Items)
                standing[item.ItemId] = new Standing(stack.StackId, item.Position, item.WiredType);
        }

        return standing;
    }

    /// <summary>
    /// Stands every box of the plan at its place. A planned stack keeps the room stack its first
    /// box is on, unless another planned stack took that one; a build that changes nothing moves
    /// nothing.
    /// </summary>
    private static async Task<Dictionary<int, Standing>> ArrangeAsync(
        BlueprintPlan plan,
        Dictionary<string, int> items,
        Dictionary<int, Standing> standing,
        IBlueprintRoom room,
        List<BlueprintError> errors,
        CancellationToken ct
    )
    {
        var taken = new HashSet<int>();

        foreach (var stack in plan.Stacks)
        {
            var first = items[stack.Boxes[0].Key];
            var stackId = standing[first].StackId;

            if (!taken.Add(stackId))
            {
                if (!await room.MoveAsync(first, 0, 0, ct).ConfigureAwait(false))
                {
                    Refused(stack.Boxes[0]);

                    continue;
                }

                standing = await StandingAsync(room, ct).ConfigureAwait(false) ?? standing;
                stackId = standing[first].StackId;
                taken.Add(stackId);
            }

            for (var position = 0; position < stack.Boxes.Count; position++)
            {
                var itemId = items[stack.Boxes[position].Key];
                var at = standing[itemId];

                if (at.StackId == stackId && at.Position == position)
                    continue;

                if (await room.MoveAsync(itemId, stackId, position, ct).ConfigureAwait(false))
                    standing[itemId] = at with { StackId = stackId, Position = position };
                else
                    Refused(stack.Boxes[position]);
            }
        }

        return standing;

        void Refused(BlueprintBox box) =>
            errors.Add(
                new BlueprintError(
                    box.ErrorNodeId,
                    "box.unmoved",
                    "The room did not move this box into its stack."
                )
            );
    }

    /// <summary>
    /// Saves on a box what its wires say, over what the box has: the source of each wired slot
    /// and the picks. In a stack a signal starts, a slot left on "the triggering furni" or "the
    /// triggering user" is moved to the signal's, since that is where they now come from.
    /// </summary>
    private static async Task WireAsync(
        BlueprintStack stack,
        BlueprintBox box,
        Dictionary<string, int> items,
        IBlueprintRoom room,
        List<BlueprintError> errors,
        CancellationToken ct
    )
    {
        var afterSignal = stack.Entry == BlueprintEntry.Signal && box.NodeId is not null;

        if (box.Wiring.IsEmpty && !box.ForwardsSelection && !afterSignal)
            return;

        if (await room.BoxAsync(items[box.Key], ct).ConfigureAwait(false) is not { } data)
        {
            if (!box.Wiring.IsEmpty)
                Fail("box.unreadable", "This node has pins wired, but it is no wired box.");

            return;
        }

        var furni = Slots(
            data.AllowedFurniSources,
            data.FurniSourceTypes,
            data.DefaultFurniSources
        );
        var users = Slots(
            data.AllowedPlayerSources,
            data.PlayerSourceTypes,
            data.DefaultPlayerSources
        );
        List<int>? picks = null;
        List<int>? secondPicks = null;
        var failed = false;

        foreach (var (slot, source) in box.Wiring.Furni.OrderBy(x => x.Key))
        {
            if (slot >= furni.Count)
            {
                Fail("pin.none", $"This box has no furni pin {slot}.");

                continue;
            }

            if (source == BlueprintSource.Selector)
            {
                Set(furni, data.AllowedFurniSources, slot, WiredFurniSourceType.SelectorItems);

                continue;
            }

            List<int> picked =
            [
                .. box.Wiring.PickedFurni.GetValueOrDefault(slot) ?? [],
                .. (box.Wiring.PickedBoxes.GetValueOrDefault(slot) ?? []).Select(x => items[x]),
            ];

            if (picks is null)
            {
                picks = picked;
                Set(furni, data.AllowedFurniSources, slot, WiredFurniSourceType.SelectedItems);
            }
            else if (secondPicks is null)
            {
                secondPicks = picked;
                Set(furni, data.AllowedFurniSources, slot, WiredFurniSourceType.SecondaryItems);
            }
            else
                Fail("pin.picks", "A box holds two lists of picked furni; a third pin has picks.");
        }

        foreach (var (slot, _) in box.Wiring.Users.OrderBy(x => x.Key))
        {
            if (slot >= users.Count)
                Fail("pin.none", $"This box has no user pin {slot}.");
            else
                Set(users, data.AllowedPlayerSources, slot, WiredPlayerSourceType.SelectorUsers);
        }

        if (failed)
            return;

        var signalled = stack.Entry == BlueprintEntry.Signal;

        if (afterSignal)
        {
            for (var slot = 0; slot < furni.Count; slot++)
            {
                if (!box.Wiring.Furni.ContainsKey(slot))
                    Swap(
                        furni,
                        data.AllowedFurniSources,
                        slot,
                        WiredFurniSourceType.TriggeredItem,
                        WiredFurniSourceType.SignalItems
                    );
            }

            for (var slot = 0; slot < users.Count; slot++)
            {
                if (!box.Wiring.Users.ContainsKey(slot))
                    Swap(
                        users,
                        data.AllowedPlayerSources,
                        slot,
                        WiredPlayerSourceType.TriggeredUser,
                        WiredPlayerSourceType.SignalUsers
                    );
            }
        }

        // A made Send Signal passes on what its stack ran for: slot 0 is the antenna, the
        // furni slot after it and the user slot are what the signal carries.
        if (box.ForwardsSelection)
        {
            Prefer(
                furni,
                data.AllowedFurniSources,
                1,
                signalled ? WiredFurniSourceType.SignalItems : WiredFurniSourceType.TriggeredItem
            );
            Prefer(
                users,
                data.AllowedPlayerSources,
                0,
                signalled ? WiredPlayerSourceType.SignalUsers : WiredPlayerSourceType.TriggeredUser
            );
        }

        if (
            Same(furni, data.FurniSourceTypes)
            && Same(users, data.PlayerSourceTypes)
            && (picks is null || picks.SequenceEqual(data.StuffIds))
            && (secondPicks is null || secondPicks.SequenceEqual(data.StuffIds2))
        )
            return;

        var saved = await room.WireAsync(
                items[box.Key],
                new WiredBoxWiringSnapshot
                {
                    StuffIds = picks,
                    StuffIds2 = secondPicks,
                    FurniSources = furni,
                    PlayerSources = users,
                },
                ct
            )
            .ConfigureAwait(false);

        if (!saved.IsSaved)
            Fail(
                "box.refused",
                saved.ErrorKey is { Length: > 0 } key
                    ? $"The box refused what is wired to it ({key})."
                    : "The box refused what is wired to it."
            );

        void Fail(string code, string message)
        {
            failed = true;
            errors.Add(new BlueprintError(box.ErrorNodeId, code, message));
        }

        void Set<T>(List<T[]> slots, List<T[]> allowed, int slot, T source)
            where T : struct
        {
            if (slot < allowed.Count && allowed[slot].Contains(source))
                slots[slot] = [source];
            else
                Fail("pin.source", $"This pin does not take {source}.");
        }
    }

    /// <summary>Each slot's sources as the box has them, a slot it never saved as its default.</summary>
    private static List<T[]> Slots<T>(List<T[]> allowed, List<T[]> current, List<T[]> defaults)
    {
        var slots = new List<T[]>(allowed.Count);

        for (var slot = 0; slot < allowed.Count; slot++)
        {
            slots.Add(
                slot < current.Count ? current[slot]
                : slot < defaults.Count ? defaults[slot]
                : []
            );
        }

        return slots;
    }

    private static void Swap<T>(List<T[]> slots, List<T[]> allowed, int slot, T from, T to)
        where T : struct
    {
        if (slots[slot].Contains(from) && allowed[slot].Contains(to))
            slots[slot] = [.. slots[slot].Select(x => x.Equals(from) ? to : x).Distinct()];
    }

    private static void Prefer<T>(List<T[]> slots, List<T[]> allowed, int slot, T source)
        where T : struct
    {
        if (slot < slots.Count && allowed[slot].Contains(source))
            slots[slot] = [source];
    }

    private static bool Same<T>(List<T[]> slots, List<T[]> current) =>
        slots.Count == current.Count
        && slots.Zip(current).All(x => x.First.SequenceEqual(x.Second));
}
