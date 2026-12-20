using System;
using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace WiredBlueprints;

/// <summary>
/// Turns a blueprint into the wired stacks that run it. It reads nothing but the graph and what
/// kind of box each node is, and changes nothing: <see cref="BlueprintBuilder"/> builds the plan
/// in a room.
/// <para>
/// A wired stack is its triggers (any of them starts it), its selectors, its add-ons, its
/// conditions (all of them must hold) and its effects. So one stack carries a trigger, the
/// conditions that follow it one after another, and the effects after them. What a single stack
/// cannot say is split off into another stack:
/// </para>
/// <list type="bullet">
/// <item>
/// A condition's False pin: the condition stands alone in its stack, and a negative stack call
/// (<c>wf_act_neg_call_stacks</c>, the caller's else branch) runs the stack that holds the False
/// side.
/// </item>
/// <item>
/// A condition that comes after an effect, beside another branch, after a condition that has a
/// False side, or inside a called stack (a called stack runs "regardless of existing conditions"):
/// the flow goes on in a stack of its own, started by a signal the first stack sends. The signal
/// carries the furni and users the first stack ran for.
/// </item>
/// </list>
/// </summary>
public static class BlueprintCompiler
{
    public const string SEND_SIGNAL = "wf_act_send_signal";
    public const string RECEIVE_SIGNAL = "wf_trg_recv_signal";
    public const string ANTENNA = "wf_antenna1";
    public const string NEGATIVE_CALL = "wf_act_neg_call_stacks";

    /// <summary>The stack that holds what runs nothing itself: channels and made antennas.</summary>
    public const string UTILITY_STACK = "utility";

    public static BlueprintPlan Compile(
        BlueprintGraph graph,
        IReadOnlyDictionary<string, WiredType> kinds
    ) => new Compilation(graph, kinds).Run();

    private sealed class Stack(string key, BlueprintEntry entry)
    {
        public string Key { get; } = key;
        public BlueprintEntry Entry { get; } = entry;
        public List<BlueprintBox> Triggers { get; } = [];
        public List<BlueprintBox> Selectors { get; } = [];
        public List<BlueprintBox> Addons { get; } = [];
        public List<BlueprintBox> Conditions { get; } = [];
        public List<BlueprintBox> Actions { get; } = [];
        public List<BlueprintBox> Others { get; } = [];

        public IEnumerable<BlueprintBox> Boxes =>
            Triggers
                .Concat(Selectors)
                .Concat(Addons)
                .Concat(Conditions)
                .Concat(Actions)
                .Concat(Others);
    }

    private sealed record DataWire(string From, string To, int Slot, bool IsUsers);

    private sealed class Compilation(
        BlueprintGraph graph,
        IReadOnlyDictionary<string, WiredType> kinds
    )
    {
        private readonly Dictionary<string, BlueprintNode> _nodes = [];
        private readonly List<BlueprintError> _errors = [];
        private readonly List<Stack> _stacks = [];
        private readonly Dictionary<string, Stack> _stackOf = [];
        private readonly Dictionary<string, BlueprintBox> _boxes = [];
        private readonly Dictionary<(string Node, string Pin), List<string>> _execOut = [];
        private readonly Dictionary<string, List<string>> _execIn = [];
        private readonly Dictionary<string, string> _selectorBefore = [];
        private readonly Dictionary<string, List<string>> _selectorAfter = [];
        private readonly Dictionary<string, string> _addonOn = [];
        private readonly List<DataWire> _data = [];
        private readonly List<(BlueprintBox Call, Stack Called)> _calls = [];
        private Stack? _utility;

        public BlueprintPlan Run()
        {
            ReadNodes();
            ReadWires();
            CheckMerges();

            if (_errors.Count == 0)
            {
                BuildFlows();
                PlaceSelectorsAndAddons();
                ReadDataWires();
                ParkTheRest();
                PickCalledStacks();
            }

            return new BlueprintPlan(
                _errors.Count == 0
                    ? [.. _stacks.Select(ToStack).Where(x => x.Boxes.Count > 0)]
                    : [],
                _errors
            );
        }

        private static BlueprintStack ToStack(Stack stack)
        {
            var planned = new BlueprintStack(stack.Key, stack.Entry);

            planned.Boxes.AddRange(stack.Boxes);

            return planned;
        }

        private void Fail(string nodeId, string code, string message) =>
            _errors.Add(new BlueprintError(nodeId, code, message));

        private WiredType KindOf(string nodeId) =>
            _nodes.TryGetValue(nodeId, out var node)
            && node.Kind == BlueprintNodeKind.Box
            && kinds.TryGetValue(nodeId, out var kind)
                ? kind
                : WiredType.None;

        private bool IsBox(string nodeId) =>
            _nodes.TryGetValue(nodeId, out var node) && node.Kind == BlueprintNodeKind.Box;

        private void ReadNodes()
        {
            foreach (var node in graph.Nodes)
            {
                if (string.IsNullOrEmpty(node.Id) || !_nodes.TryAdd(node.Id, node))
                {
                    Fail(node.Id, "node.duplicate", "Two nodes have the same id.");

                    continue;
                }

                if (node.Kind == BlueprintNodeKind.Pick)
                    continue;

                if (string.IsNullOrWhiteSpace(node.Type))
                    Fail(node.Id, "node.untyped", "This node does not say which furni it is.");
                else if (node.Kind == BlueprintNodeKind.Box && KindOf(node.Id) == WiredType.None)
                    Fail(node.Id, "node.not_wired", $"'{node.Type}' is not a wired box.");
                else
                    _boxes[node.Id] = new BlueprintBox(node.Id, node.Id, node.Type);
            }
        }

        private void ReadWires()
        {
            foreach (var wire in graph.Wires)
            {
                if (!_nodes.ContainsKey(wire.From) || !_nodes.ContainsKey(wire.To))
                {
                    Fail(
                        _nodes.ContainsKey(wire.To) ? wire.To : wire.From,
                        "wire.dangling",
                        "A wire leads to a node that is not in the blueprint."
                    );

                    continue;
                }

                var from = KindOf(wire.From);
                var to = KindOf(wire.To);

                if (wire.ToPin == BlueprintPins.EXEC)
                    ReadExecWire(wire, from, to);
                else if (wire.ToPin == BlueprintPins.IN)
                    ReadSelectorChain(wire, from, to);
                else if (wire.ToPin == BlueprintPins.ADDONS)
                    ReadAddonWire(wire, from, to);
                else if (BlueprintPins.TrySlot(wire.ToPin, BlueprintPins.FURNI, out var furniSlot))
                    ReadDataWire(wire, furniSlot, isUsers: false);
                else if (BlueprintPins.TrySlot(wire.ToPin, BlueprintPins.USERS, out var userSlot))
                    ReadDataWire(wire, userSlot, isUsers: true);
                else
                    Fail(wire.To, "wire.pin", $"This node has no pin '{wire.ToPin}'.");
            }
        }

        private void ReadExecWire(BlueprintWire wire, WiredType from, WiredType to)
        {
            var leaves = from switch
            {
                WiredType.Trigger or WiredType.Action => wire.FromPin == BlueprintPins.THEN,
                WiredType.Condition => wire.FromPin is BlueprintPins.TRUE or BlueprintPins.FALSE,
                _ => false,
            };

            if (!leaves || to is not (WiredType.Condition or WiredType.Action))
            {
                Fail(
                    wire.To,
                    "wire.flow",
                    "Flow runs from a trigger, a condition or an effect into a condition or an effect."
                );

                return;
            }

            var targets = Targets(wire.From, wire.FromPin, create: true);

            if (targets.Contains(wire.To))
                return;

            targets.Add(wire.To);
            ListOf(_execIn, wire.To).Add(wire.From);
        }

        private void ReadSelectorChain(BlueprintWire wire, WiredType from, WiredType to)
        {
            if (
                from != WiredType.Selector
                || to != WiredType.Selector
                || wire.FromPin != BlueprintPins.OUT
            )
                Fail(wire.To, "wire.selector", "Only a selector follows a selector.");
            else if (!_selectorBefore.TryAdd(wire.To, wire.From))
                Fail(wire.To, "selector.inputs", "A selector follows one selector, not two.");
            else
                ListOf(_selectorAfter, wire.From).Add(wire.To);
        }

        private void ReadAddonWire(BlueprintWire wire, WiredType from, WiredType to)
        {
            if (
                from != WiredType.Addon
                || wire.FromPin != BlueprintPins.ATTACH
                || to is not (WiredType.Trigger or WiredType.Condition or WiredType.Action)
            )
                Fail(
                    wire.From,
                    "wire.addon",
                    "An add-on is attached to a trigger, a condition or an effect."
                );
            else if (!_addonOn.TryAdd(wire.From, wire.To))
                Fail(wire.From, "addon.twice", "An add-on changes one stack; attach it once.");
        }

        private void ReadDataWire(BlueprintWire wire, int slot, bool isUsers)
        {
            var source = _nodes[wire.From];
            var gives =
                wire.FromPin == BlueprintPins.OUT
                && (
                    source.Kind != BlueprintNodeKind.Box || KindOf(wire.From) == WiredType.Selector
                );

            if (!gives || !IsBox(wire.To))
                Fail(
                    wire.To,
                    "wire.data",
                    "A furni or user pin takes a selector, a furni pick or a channel."
                );
            else if (isUsers && source.Kind != BlueprintNodeKind.Box)
                Fail(wire.To, "wire.users", "A user pin takes a selector.");
            else
                _data.Add(new DataWire(wire.From, wire.To, slot, isUsers));
        }

        /// <summary>
        /// A node reached from two places is one stack only when both are triggers that start
        /// the same flow: a stack is started by any of its triggers.
        /// </summary>
        private void CheckMerges()
        {
            foreach (var (nodeId, sources) in _execIn)
            {
                if (sources.Count < 2)
                    continue;

                var sameStart =
                    sources.All(x => KindOf(x) == WiredType.Trigger)
                    && sources
                        .Select(x => string.Join('\n', Targets(x, BlueprintPins.THEN).Order()))
                        .Distinct()
                        .Count() == 1;

                if (!sameStart)
                    Fail(
                        nodeId,
                        "flow.merge",
                        "Two flows meet here. Only triggers that start the same flow may share what follows."
                    );
            }
        }

        private void BuildFlows()
        {
            var seen = new HashSet<string>();

            foreach (var node in graph.Nodes)
            {
                if (KindOf(node.Id) != WiredType.Trigger || !seen.Add(node.Id))
                    continue;

                var targets = Targets(node.Id, BlueprintPins.THEN);

                if (targets.Count == 0)
                    continue;

                var stack = NewStack("stack:" + node.Id, BlueprintEntry.Trigger);
                var start = string.Join('\n', targets.Order());

                // Every trigger that starts this same flow starts this stack.
                foreach (var other in graph.Nodes)
                {
                    if (
                        KindOf(other.Id) == WiredType.Trigger
                        && string.Join('\n', Targets(other.Id, BlueprintPins.THEN).Order()) == start
                    )
                    {
                        seen.Add(other.Id);
                        Place(other.Id, stack);
                        stack.Triggers.Add(_boxes[other.Id]);
                    }
                }

                Flow(stack, targets, conditionsMayJoin: true);
            }
        }

        /// <summary>
        /// Puts what follows into <paramref name="stack"/>. A condition joins the stack's own
        /// while nothing else has been put in beside or before it; after that it gets a stack
        /// of its own.
        /// </summary>
        private void Flow(Stack stack, List<string> targets, bool conditionsMayJoin)
        {
            if (
                conditionsMayJoin
                && targets.Count == 1
                && KindOf(targets[0]) == WiredType.Condition
            )
            {
                JoinCondition(stack, targets[0]);

                return;
            }

            foreach (var target in targets)
            {
                if (KindOf(target) == WiredType.Condition)
                {
                    Hop(stack, target);

                    continue;
                }

                if (!Place(target, stack))
                    continue;

                stack.Actions.Add(_boxes[target]);
                Flow(stack, Targets(target, BlueprintPins.THEN), conditionsMayJoin: false);
            }
        }

        private void JoinCondition(Stack stack, string condition)
        {
            var whenFalse = Targets(condition, BlueprintPins.FALSE);

            // The else branch of a stack runs when any of its conditions fails, so a condition
            // with a False side shares its stack with no other.
            if (whenFalse.Count > 0 && stack.Conditions.Count > 0)
            {
                Hop(stack, condition);

                return;
            }

            if (!Place(condition, stack))
                return;

            stack.Conditions.Add(_boxes[condition]);

            if (whenFalse.Count == 0)
            {
                Flow(stack, Targets(condition, BlueprintPins.TRUE), conditionsMayJoin: true);

                return;
            }

            var otherwise = NewStack("else:" + condition, BlueprintEntry.Call);
            var call = new BlueprintBox("else-call:" + condition, null, NEGATIVE_CALL)
            {
                ErrorNodeId = condition,
            };

            stack.Actions.Add(call);
            _calls.Add((call, otherwise));
            Flow(otherwise, whenFalse, conditionsMayJoin: false);
            Flow(stack, Targets(condition, BlueprintPins.TRUE), conditionsMayJoin: false);
        }

        /// <summary>
        /// Carries the flow on at <paramref name="condition"/> in a stack of its own, which a
        /// signal from <paramref name="stack"/> starts.
        /// </summary>
        private void Hop(Stack stack, string condition)
        {
            var antenna = new BlueprintBox("hop-antenna:" + condition, null, ANTENNA)
            {
                ErrorNodeId = condition,
            };
            var send = new BlueprintBox("hop-send:" + condition, null, SEND_SIGNAL)
            {
                ErrorNodeId = condition,
                ForwardsSelection = true,
            };
            var receive = new BlueprintBox("hop-receive:" + condition, null, RECEIVE_SIGNAL)
            {
                ErrorNodeId = condition,
            };
            var next = NewStack("hop:" + condition, BlueprintEntry.Signal);

            PickBox(send, 0, antenna.Key);
            PickBox(receive, 0, antenna.Key);
            Utility().Others.Add(antenna);
            stack.Actions.Add(send);
            next.Triggers.Add(receive);
            Flow(next, [condition], conditionsMayJoin: true);
        }

        private void PlaceSelectorsAndAddons()
        {
            foreach (var node in graph.Nodes)
            {
                if (KindOf(node.Id) == WiredType.Addon && StackFor(node.Id, []) is { } stack)
                {
                    _stackOf[node.Id] = stack;
                    stack.Addons.Add(_boxes[node.Id]);
                }
            }

            var placing = new List<string>();

            foreach (var node in graph.Nodes)
            {
                if (KindOf(node.Id) == WiredType.Selector)
                    PlaceSelector(node.Id, placing);
            }
        }

        /// <summary>A selector stands in the stack of what it feeds, after the selector before it.</summary>
        private void PlaceSelector(string selector, List<string> placing)
        {
            if (_stackOf.ContainsKey(selector) || placing.Contains(selector))
                return;

            placing.Add(selector);

            if (_selectorBefore.TryGetValue(selector, out var before))
                PlaceSelector(before, placing);

            foreach (var feeding in _data.Where(x => x.To == selector && IsSelector(x.From)))
                PlaceSelector(feeding.From, placing);

            if (StackFor(selector, []) is { } stack)
            {
                _stackOf[selector] = stack;
                stack.Selectors.Add(_boxes[selector]);
            }

            placing.Remove(selector);
        }

        private bool IsSelector(string nodeId) => KindOf(nodeId) == WiredType.Selector;

        /// <summary>
        /// The stack a selector or an add-on belongs to: that of what it is wired to. Null when
        /// that is in no stack; an error when it is wired into two.
        /// </summary>
        private Stack? StackFor(string nodeId, HashSet<string> asking)
        {
            if (_stackOf.TryGetValue(nodeId, out var placed))
                return placed;

            if (!asking.Add(nodeId))
                return null;

            if (KindOf(nodeId) == WiredType.Addon)
                return _addonOn.TryGetValue(nodeId, out var on) ? StackFor(on, asking) : null;

            if (KindOf(nodeId) != WiredType.Selector)
                return null;

            var stacks = _data
                .Where(x => x.From == nodeId)
                .Select(x => x.To)
                .Concat(_selectorAfter.GetValueOrDefault(nodeId) ?? [])
                .Select(x => StackFor(x, asking))
                .OfType<Stack>()
                .Distinct()
                .ToList();

            if (stacks.Count > 1)
                Fail(
                    nodeId,
                    "selector.shared",
                    "This selector feeds nodes that run in different stacks. Give each its own selector."
                );

            return stacks.FirstOrDefault();
        }

        private void ReadDataWires()
        {
            // The selectors of a stack make one selection of furni and one of users between
            // them, so two that feed different boxes would each get the other's as well.
            var feeding = new Dictionary<(Stack Stack, bool IsUsers), string>();

            foreach (var wire in _data)
            {
                if (!_boxes.TryGetValue(wire.To, out var box))
                    continue;

                var sources = wire.IsUsers ? box.Wiring.Users : box.Wiring.Furni;
                var source = IsSelector(wire.From)
                    ? BlueprintSource.Selector
                    : BlueprintSource.Picks;

                if (
                    sources.TryGetValue(wire.Slot, out var wired)
                    && (wired != source || IsSelector(wire.From))
                )
                {
                    Fail(
                        wire.To,
                        "pin.mixed",
                        "A pin takes one selector, or furni picks and channels, not both."
                    );

                    continue;
                }

                sources[wire.Slot] = source;

                if (source == BlueprintSource.Picks)
                {
                    var node = _nodes[wire.From];

                    if (node.Kind == BlueprintNodeKind.Pick)
                        ListOf(box.Wiring.PickedFurni, wire.Slot).AddRange(node.Furni);
                    else
                        ListOf(box.Wiring.PickedBoxes, wire.Slot).Add(node.Id);

                    continue;
                }

                if (
                    IsSelector(wire.To)
                    || !_stackOf.TryGetValue(wire.To, out var stack)
                    || feeding.TryAdd((stack, wire.IsUsers), wire.From)
                    || feeding[(stack, wire.IsUsers)] == wire.From
                )
                    continue;

                Fail(
                    wire.From,
                    "selector.conflict",
                    "Another selector already feeds this stack; their selections would be merged. Chain the selectors, or split the flow."
                );
            }
        }

        /// <summary>
        /// A node no flow reaches keeps its item, alone on a stack, so that what was set on it
        /// is not lost while the blueprint is being drawn. Channels share the utility stack.
        /// </summary>
        private void ParkTheRest()
        {
            foreach (var node in graph.Nodes)
            {
                if (!_boxes.TryGetValue(node.Id, out var box) || _stackOf.ContainsKey(node.Id))
                    continue;

                if (node.Kind == BlueprintNodeKind.Channel)
                {
                    Utility().Others.Add(box);

                    continue;
                }

                var parked = NewStack("park:" + node.Id, BlueprintEntry.None);

                _stackOf[node.Id] = parked;
                parked.Others.Add(box);
            }
        }

        private void PickCalledStacks()
        {
            foreach (var (call, called) in _calls)
            {
                if (called.Boxes.FirstOrDefault() is { } first)
                    PickBox(call, 0, first.Key);
            }
        }

        private static void PickBox(BlueprintBox box, int slot, string pickedKey)
        {
            box.Wiring.Furni[slot] = BlueprintSource.Picks;
            ListOf(box.Wiring.PickedBoxes, slot).Add(pickedKey);
        }

        private bool Place(string nodeId, Stack stack)
        {
            if (_stackOf.TryAdd(nodeId, stack))
                return true;

            Fail(nodeId, "flow.loop", "The flow comes back to this node.");

            return false;
        }

        private Stack NewStack(string key, BlueprintEntry entry)
        {
            var stack = new Stack(key, entry);

            _stacks.Add(stack);

            return stack;
        }

        private Stack Utility() => _utility ??= NewStack(UTILITY_STACK, BlueprintEntry.None);

        private List<string> Targets(string nodeId, string pin, bool create = false)
        {
            if (_execOut.TryGetValue((nodeId, pin), out var targets))
                return targets;

            targets = [];

            if (create)
                _execOut[(nodeId, pin)] = targets;

            return targets;
        }

        private static List<TValue> ListOf<TKey, TValue>(
            Dictionary<TKey, List<TValue>> lists,
            TKey key
        )
            where TKey : notnull
        {
            if (!lists.TryGetValue(key, out var list))
                lists[key] = list = [];

            return list;
        }
    }
}
