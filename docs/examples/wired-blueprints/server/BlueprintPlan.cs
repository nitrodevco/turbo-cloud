using System.Collections.Generic;

namespace WiredBlueprints;

/// <summary>Why a blueprint cannot be built as drawn, naming the node to look at.</summary>
public sealed record BlueprintError(string NodeId, string Code, string Message);

/// <summary>Where a slot of a box takes its furni or users from, as the wires say.</summary>
public enum BlueprintSource
{
    /// <summary>The selectors of the box's stack.</summary>
    Selector = 0,

    /// <summary>The furni picked for the box: room furni, and the virtual items of other boxes.</summary>
    Picks = 1,
}

/// <summary>
/// What the wires into one box decide: for each wired slot its source, and the picks of the
/// slots that take picks. <see cref="PickedBoxes"/> are boxes of the plan, by key, picked for
/// what they are (an antenna, a Link, a box of the stack to call).
/// </summary>
public sealed record BlueprintWiring
{
    public Dictionary<int, BlueprintSource> Furni { get; } = [];

    public Dictionary<int, BlueprintSource> Users { get; } = [];

    public Dictionary<int, List<int>> PickedFurni { get; } = [];

    public Dictionary<int, List<string>> PickedBoxes { get; } = [];

    public bool IsEmpty => Furni.Count == 0 && Users.Count == 0;
}

/// <summary>
/// One box of a planned stack: a node's (<see cref="NodeId"/>), or one the build makes itself to
/// join two stacks (<see cref="NodeId"/> null, <see cref="Type"/> the furni to make). Its
/// <see cref="Key"/> is the node's id or names what a made box is for, the same on every build.
/// </summary>
public sealed record BlueprintBox(string Key, string? NodeId, string Type)
{
    public BlueprintWiring Wiring { get; } = new();

    /// <summary>The node an error about this box names: its own, or the one it was made for.</summary>
    public string ErrorNodeId { get; init; } = NodeId ?? string.Empty;

    /// <summary>
    /// For a made Send Signal: forward the furni and users this stack runs for, so the stack it
    /// signals runs for them too.
    /// </summary>
    public bool ForwardsSelection { get; init; }
}

/// <summary>How a planned stack is started.</summary>
public enum BlueprintEntry
{
    /// <summary>By its own triggers.</summary>
    Trigger = 0,

    /// <summary>
    /// By a signal from another stack of the blueprint: the triggering furni and user reach it
    /// as the signal's.
    /// </summary>
    Signal = 1,

    /// <summary>By a stack call from another stack of the blueprint.</summary>
    Call = 2,

    /// <summary>By nothing: nodes that are wired to no flow, kept so their settings are.</summary>
    None = 3,
}

/// <summary>One wired stack to build, its boxes lowest first.</summary>
public sealed record BlueprintStack(string Key, BlueprintEntry Entry)
{
    public List<BlueprintBox> Boxes { get; } = [];
}

/// <summary>What a blueprint compiles to: the stacks to build, or why it cannot be built.</summary>
public sealed record BlueprintPlan(List<BlueprintStack> Stacks, List<BlueprintError> Errors)
{
    public bool IsValid => Errors.Count == 0;
}
