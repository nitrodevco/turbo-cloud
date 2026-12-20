using System;
using System.Collections.Generic;

namespace WiredBlueprints;

/// <summary>What a node of a blueprint is.</summary>
public enum BlueprintNodeKind
{
    /// <summary>A wired box: a trigger, condition, effect, selector, add-on or variable.</summary>
    Box = 0,

    /// <summary>Furni of the room, picked by id, for a box's furni pin.</summary>
    Pick = 1,

    /// <summary>
    /// A virtual furni boxes pick for what it is: an antenna (a signal channel) or a Wired Link.
    /// </summary>
    Channel = 2,
}

/// <summary>
/// One node. A box or channel names the furni definition it is (<see cref="Type"/>,
/// <c>wf_trg_says_something</c>) and, once the blueprint was built, the virtual item that runs
/// it (<see cref="ItemId"/>): the box's own settings live in that item, saved by the wired editor
/// as a placed box's are. <see cref="X"/> and <see cref="Y"/> are where it is drawn.
/// </summary>
public sealed record BlueprintNode
{
    public required string Id { get; init; }

    public BlueprintNodeKind Kind { get; init; }

    public string Type { get; init; } = string.Empty;

    public int ItemId { get; init; }

    public List<int> Furni { get; init; } = [];

    public string Label { get; init; } = string.Empty;

    public double X { get; init; }

    public double Y { get; init; }
}

/// <summary>
/// A wire from one node's output pin to another's input pin (<see cref="BlueprintPins"/>).
/// </summary>
public sealed record BlueprintWire(string From, string FromPin, string To, string ToPin);

/// <summary>
/// A frame with a line of text, drawn behind the nodes it is about. Nothing is built of it.
/// </summary>
public sealed record BlueprintComment
{
    public required string Id { get; init; }

    public string Text { get; init; } = string.Empty;

    public double X { get; init; }

    public double Y { get; init; }

    public double Width { get; init; }

    public double Height { get; init; }
}

/// <summary>
/// One blueprint of a room. <see cref="Generated"/> holds the items the build made that no node
/// stands for (the boxes that join two stacks), by what they are for, so the next build finds
/// them again; <see cref="Owned"/> is every virtual item the last build left in the room, which
/// is all a build may remove.
/// </summary>
public sealed record BlueprintGraph
{
    public required string Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public List<BlueprintNode> Nodes { get; init; } = [];

    public List<BlueprintWire> Wires { get; init; } = [];

    public List<BlueprintComment> Comments { get; init; } = [];

    public Dictionary<string, int> Generated { get; init; } = [];

    public List<int> Owned { get; init; } = [];
}

/// <summary>The pins a wire names.</summary>
public static class BlueprintPins
{
    /// <summary>Into a condition or an effect: run it.</summary>
    public const string EXEC = "exec";

    /// <summary>Out of a trigger or an effect: what runs next.</summary>
    public const string THEN = "then";

    /// <summary>Out of a condition: what runs when it holds.</summary>
    public const string TRUE = "true";

    /// <summary>Out of a condition: what runs when it does not.</summary>
    public const string FALSE = "false";

    /// <summary>Out of a selector, a pick or a channel: the furni or users it stands for.</summary>
    public const string OUT = "out";

    /// <summary>Into a selector: the selector that runs before it in the same stack.</summary>
    public const string IN = "in";

    /// <summary>Out of an add-on: the node whose stack it changes.</summary>
    public const string ATTACH = "attach";

    /// <summary>Into a trigger, condition or effect: the add-ons of its stack.</summary>
    public const string ADDONS = "addons";

    /// <summary>Into a box: its furni slot <c>n</c>, as <c>furni:n</c>.</summary>
    public const string FURNI = "furni:";

    /// <summary>Into a box: its user slot <c>n</c>, as <c>users:n</c>.</summary>
    public const string USERS = "users:";

    public static bool TrySlot(string pin, string prefix, out int slot)
    {
        slot = -1;

        return pin.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(pin.AsSpan(prefix.Length), out slot)
            && slot >= 0;
    }
}
