using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Rooms.Enums.Wired;
using Xunit;

namespace WiredBlueprints.Tests;

/// <summary>
/// What a drawing compiles to: which boxes share a stack, in what order, what the build adds to
/// join stacks, and the errors that name the node to look at.
/// </summary>
public sealed class BlueprintCompilerTests
{
    private readonly List<BlueprintNode> _nodes = [];
    private readonly List<BlueprintWire> _wires = [];
    private readonly Dictionary<string, WiredType> _kinds = [];

    [Fact]
    public void A_trigger_its_condition_and_its_effects_are_one_stack_lowest_first()
    {
        Box("say", WiredType.Trigger);
        Box("has", WiredType.Condition);
        Box("toggle", WiredType.Action);
        Box("move", WiredType.Action);
        Flow("say", "has");
        Flow("has", "toggle", BlueprintPins.TRUE);
        Flow("toggle", "move");

        var plan = Compile();

        Assert.True(plan.IsValid);
        Assert.Equal(["say", "has", "toggle", "move"], Keys(Assert.Single(plan.Stacks)));
        Assert.Equal(BlueprintEntry.Trigger, plan.Stacks[0].Entry);
    }

    [Fact]
    public void Triggers_that_start_the_same_flow_share_its_stack()
    {
        Box("say", WiredType.Trigger);
        Box("walk", WiredType.Trigger);
        Box("toggle", WiredType.Action);
        Flow("say", "toggle");
        Flow("walk", "toggle");

        var plan = Compile();

        Assert.True(plan.IsValid);
        Assert.Equal(["say", "walk", "toggle"], Keys(Assert.Single(plan.Stacks)));
    }

    [Fact]
    public void Two_flows_that_meet_are_an_error_on_the_node_they_meet_at()
    {
        Box("say", WiredType.Trigger);
        Box("walk", WiredType.Trigger);
        Box("toggle", WiredType.Action);
        Box("move", WiredType.Action);
        Flow("say", "toggle");
        Flow("walk", "move");
        Flow("move", "toggle");

        var error = Assert.Single(Compile().Errors);

        Assert.Equal(("toggle", "flow.merge"), (error.NodeId, error.Code));
    }

    /// <summary>
    /// A stack's else branch is its negative actions, and a blueprint's False side may hold any
    /// flow: it becomes a stack of its own that a negative Call Stacks in the first one runs.
    /// </summary>
    [Fact]
    public void The_false_side_of_a_condition_is_a_stack_the_first_one_calls_when_it_fails()
    {
        Box("say", WiredType.Trigger);
        Box("has", WiredType.Condition);
        Box("toggle", WiredType.Action);
        Box("kick", WiredType.Action);
        Flow("say", "has");
        Flow("has", "toggle", BlueprintPins.TRUE);
        Flow("has", "kick", BlueprintPins.FALSE);

        var plan = Compile();

        Assert.True(plan.IsValid);

        var main = Stack(plan, "stack:say");
        var otherwise = Stack(plan, "else:has");

        Assert.Equal(["say", "has", "else-call:has", "toggle"], Keys(main));
        Assert.Equal(BlueprintEntry.Call, otherwise.Entry);
        Assert.Equal(["kick"], Keys(otherwise));

        var call = main.Boxes[2];

        Assert.Null(call.NodeId);
        Assert.Equal(BlueprintCompiler.NEGATIVE_CALL, call.Type);
        Assert.Equal("has", call.ErrorNodeId);
        Assert.Equal(["kick"], call.Wiring.PickedBoxes[0]);
    }

    /// <summary>
    /// A stack checks its conditions before any of its effects, so a condition drawn after an
    /// effect starts a stack of its own, which a signal carries the flow into.
    /// </summary>
    [Fact]
    public void A_condition_after_an_effect_runs_in_a_stack_a_signal_starts()
    {
        Box("say", WiredType.Trigger);
        Box("toggle", WiredType.Action);
        Box("has", WiredType.Condition);
        Box("move", WiredType.Action);
        Flow("say", "toggle");
        Flow("toggle", "has");
        Flow("has", "move", BlueprintPins.TRUE);

        var plan = Compile();

        Assert.True(plan.IsValid);
        Assert.Equal(["say", "toggle", "hop-send:has"], Keys(Stack(plan, "stack:say")));

        var next = Stack(plan, "hop:has");

        Assert.Equal(BlueprintEntry.Signal, next.Entry);
        Assert.Equal(["hop-receive:has", "has", "move"], Keys(next));
        Assert.Equal(["hop-antenna:has"], Keys(Stack(plan, BlueprintCompiler.UTILITY_STACK)));

        var send = Stack(plan, "stack:say").Boxes[2];

        Assert.True(send.ForwardsSelection);
        Assert.Equal(["hop-antenna:has"], send.Wiring.PickedBoxes[0]);
        Assert.Equal(["hop-antenna:has"], next.Boxes[0].Wiring.PickedBoxes[0]);
    }

    [Fact]
    public void Conditions_a_trigger_fans_out_to_each_get_their_own_stack()
    {
        Box("say", WiredType.Trigger);
        Box("has", WiredType.Condition);
        Box("team", WiredType.Condition);
        Box("toggle", WiredType.Action);
        Box("move", WiredType.Action);
        Flow("say", "has");
        Flow("say", "team");
        Flow("has", "toggle", BlueprintPins.TRUE);
        Flow("team", "move", BlueprintPins.TRUE);

        var plan = Compile();

        Assert.True(plan.IsValid);
        Assert.Equal(["say", "hop-send:has", "hop-send:team"], Keys(Stack(plan, "stack:say")));
        Assert.Equal(["hop-receive:has", "has", "toggle"], Keys(Stack(plan, "hop:has")));
        Assert.Equal(["hop-receive:team", "team", "move"], Keys(Stack(plan, "hop:team")));
    }

    [Fact]
    public void A_flow_that_comes_back_to_a_node_is_an_error()
    {
        Box("say", WiredType.Trigger);
        Box("toggle", WiredType.Action);
        Box("move", WiredType.Action);
        Flow("say", "toggle");
        Flow("toggle", "move");
        Flow("move", "toggle");

        Assert.Contains(Compile().Errors, x => x.Code is "flow.loop" or "flow.merge");
    }

    [Fact]
    public void A_selector_and_an_add_on_stand_in_the_stack_of_what_they_are_wired_to()
    {
        Box("say", WiredType.Trigger);
        Box("toggle", WiredType.Action);
        Box("area", WiredType.Selector);
        Box("filter", WiredType.Selector);
        Box("once", WiredType.Addon);
        Flow("say", "toggle");
        Wire("area", BlueprintPins.OUT, "filter", BlueprintPins.IN);
        Wire("filter", BlueprintPins.OUT, "toggle", BlueprintPins.FURNI + 0);
        Wire("once", BlueprintPins.ATTACH, "say", BlueprintPins.ADDONS);

        var plan = Compile();

        Assert.True(plan.IsValid);

        var stack = Assert.Single(plan.Stacks);

        Assert.Equal(["say", "area", "filter", "once", "toggle"], Keys(stack));
        Assert.Equal(BlueprintSource.Selector, stack.Boxes[4].Wiring.Furni[0]);
    }

    [Fact]
    public void An_add_on_is_a_stacks_and_is_attached_to_its_trigger_alone()
    {
        Box("say", WiredType.Trigger);
        Box("toggle", WiredType.Action);
        Box("once", WiredType.Addon);
        Flow("say", "toggle");
        Wire("once", BlueprintPins.ATTACH, "toggle", BlueprintPins.ADDONS);

        Assert.Contains(Compile().Errors, x => x.NodeId == "once" && x.Code == "wire.addon");
    }

    [Fact]
    public void A_selector_feeding_two_stacks_is_an_error_on_the_selector()
    {
        Box("say", WiredType.Trigger);
        Box("walk", WiredType.Trigger);
        Box("toggle", WiredType.Action);
        Box("move", WiredType.Action);
        Box("area", WiredType.Selector);
        Flow("say", "toggle");
        Flow("walk", "move");
        Wire("area", BlueprintPins.OUT, "toggle", BlueprintPins.FURNI + 0);
        Wire("area", BlueprintPins.OUT, "move", BlueprintPins.FURNI + 0);

        Assert.Contains(Compile().Errors, x => x is { NodeId: "area", Code: "selector.shared" });
    }

    /// <summary>
    /// A stack's selectors make one selection between them: two that feed different boxes of it
    /// would each see the other's furni as well.
    /// </summary>
    [Fact]
    public void Two_selectors_feeding_different_boxes_of_one_stack_are_an_error()
    {
        Box("say", WiredType.Trigger);
        Box("toggle", WiredType.Action);
        Box("move", WiredType.Action);
        Box("area", WiredType.Selector);
        Box("type", WiredType.Selector);
        Flow("say", "toggle");
        Flow("toggle", "move");
        Wire("area", BlueprintPins.OUT, "toggle", BlueprintPins.FURNI + 0);
        Wire("type", BlueprintPins.OUT, "move", BlueprintPins.FURNI + 0);

        Assert.Contains(Compile().Errors, x => x is { NodeId: "type", Code: "selector.conflict" });
    }

    [Fact]
    public void Picked_furni_and_channels_reach_the_pin_they_are_wired_to()
    {
        Box("say", WiredType.Trigger);
        Box("send", WiredType.Action);
        _nodes.Add(
            new BlueprintNode
            {
                Id = "doors",
                Kind = BlueprintNodeKind.Pick,
                Furni = [7, 9],
            }
        );
        _nodes.Add(
            new BlueprintNode
            {
                Id = "channel",
                Kind = BlueprintNodeKind.Channel,
                Type = BlueprintCompiler.ANTENNA,
            }
        );
        Flow("say", "send");
        Wire("channel", BlueprintPins.OUT, "send", BlueprintPins.FURNI + 0);
        Wire("doors", BlueprintPins.OUT, "send", BlueprintPins.FURNI + 1);

        var plan = Compile();

        Assert.True(plan.IsValid);

        var wiring = Stack(plan, "stack:say").Boxes[1].Wiring;

        Assert.Equal(["channel"], wiring.PickedBoxes[0]);
        Assert.Equal([7, 9], wiring.PickedFurni[1]);
        Assert.Equal(["channel"], Keys(Stack(plan, BlueprintCompiler.UTILITY_STACK)));
    }

    [Fact]
    public void A_pin_takes_a_selector_or_picks_not_both()
    {
        Box("say", WiredType.Trigger);
        Box("toggle", WiredType.Action);
        Box("area", WiredType.Selector);
        _nodes.Add(
            new BlueprintNode
            {
                Id = "doors",
                Kind = BlueprintNodeKind.Pick,
                Furni = [7],
            }
        );
        Flow("say", "toggle");
        Wire("area", BlueprintPins.OUT, "toggle", BlueprintPins.FURNI + 0);
        Wire("doors", BlueprintPins.OUT, "toggle", BlueprintPins.FURNI + 0);

        Assert.Contains(Compile().Errors, x => x is { NodeId: "toggle", Code: "pin.mixed" });
    }

    /// <summary>A node not wired into a flow yet keeps its item, so what was set on it stays.</summary>
    [Fact]
    public void A_node_no_flow_reaches_is_parked_on_a_stack_of_its_own()
    {
        Box("say", WiredType.Trigger);
        Box("toggle", WiredType.Action);

        var plan = Compile();

        Assert.True(plan.IsValid);
        Assert.Equal(2, plan.Stacks.Count);
        Assert.All(plan.Stacks, x => Assert.Equal(BlueprintEntry.None, x.Entry));
    }

    [Fact]
    public void Wires_that_make_no_sense_name_the_node_and_nothing_is_planned()
    {
        Box("say", WiredType.Trigger);
        Box("toggle", WiredType.Action);
        _nodes.Add(new BlueprintNode { Id = "chair", Type = "chair_plasto" });
        Flow("toggle", "say");
        Wire("say", BlueprintPins.THEN, "gone", BlueprintPins.EXEC);

        var plan = Compile();

        Assert.Empty(plan.Stacks);
        Assert.Contains(plan.Errors, x => x is { NodeId: "chair", Code: "node.not_wired" });
        Assert.Contains(plan.Errors, x => x is { NodeId: "say", Code: "wire.flow" });
        Assert.Contains(plan.Errors, x => x is { NodeId: "say", Code: "wire.dangling" });
    }

    private void Box(string id, WiredType kind)
    {
        _nodes.Add(new BlueprintNode { Id = id, Type = "wf_" + id });
        _kinds[id] = kind;
    }

    private void Flow(string from, string to, string pin = BlueprintPins.THEN) =>
        Wire(from, pin, to, BlueprintPins.EXEC);

    private void Wire(string from, string fromPin, string to, string toPin) =>
        _wires.Add(new BlueprintWire(from, fromPin, to, toPin));

    private BlueprintPlan Compile() =>
        BlueprintCompiler.Compile(
            new BlueprintGraph
            {
                Id = "test",
                Nodes = _nodes,
                Wires = _wires,
            },
            _kinds
        );

    private static BlueprintStack Stack(BlueprintPlan plan, string key) =>
        Assert.Single(plan.Stacks, x => x.Key == key);

    private static List<string> Keys(BlueprintStack stack) => [.. stack.Boxes.Select(x => x.Key)];
}
