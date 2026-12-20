using System.Collections.Immutable;
using Turbo.Primitives.Plugins.Messages;

namespace WiredBlueprints;

// The named messages between the plugin and its editor (docs/plugin-messages.md). A blueprint
// travels as JSON (BlueprintJson): the editor draws it, the server only reads it to build.

/// <summary>Client to server: "show me the blueprints of the room I am in".</summary>
[PluginMessage("wiredblueprints.open")]
public sealed record OpenBlueprints : IPluginMessage;

/// <summary>
/// Server to client: whether the player may build in this room and, when they may, the wired the
/// hotel has to draw with, every blueprint of the room (each as JSON) and the pins of the boxes
/// in them.
/// </summary>
[PluginMessage("wiredblueprints.list")]
public sealed record BlueprintList(
    bool Allowed,
    ImmutableArray<ToolboxEntry> Toolbox,
    ImmutableArray<string> Graphs,
    ImmutableArray<TypePins> Pins
) : IPluginMessage;

/// <summary>Client to server: keep this blueprint and build it in the room.</summary>
[PluginMessage("wiredblueprints.save")]
public sealed record SaveBlueprint(string Graph) : IPluginMessage;

/// <summary>Client to server: take this blueprint and everything it built out of the room.</summary>
[PluginMessage("wiredblueprints.delete")]
public sealed record DeleteBlueprint(string Id) : IPluginMessage;

/// <summary>
/// Client to server: open the wired form of this node's box. The server answers with the hotel's
/// own "open this box" packet, so the client shows the form it shows for a placed box and saves
/// it the same way.
/// </summary>
[PluginMessage("wiredblueprints.configure")]
public sealed record ConfigureBlueprintNode(string Id, string NodeId) : IPluginMessage;

/// <summary>
/// Server to client, after a save or a delete: the blueprint as it now is (its nodes carrying
/// the items that run them; empty when it was deleted), and why it could not be built as drawn.
/// With errors the room still runs what the last good build left.
/// <see cref="Pins"/> are the pins of its boxes.
/// </summary>
[PluginMessage("wiredblueprints.built")]
public sealed record BlueprintBuilt(
    string Id,
    string Graph,
    ImmutableArray<BlueprintError> Errors,
    ImmutableArray<TypePins> Pins
) : IPluginMessage;

/// <summary>Client to server: what the room now holds of this blueprint.</summary>
[PluginMessage("wiredblueprints.describe")]
public sealed record DescribeBlueprint(string Id) : IPluginMessage;

/// <summary>What a node's box is set to, in a line: the text its wired form holds.</summary>
public sealed record NodeSummary(string NodeId, string Text);

/// <summary>
/// Server to client: the stacks this blueprint's boxes stand in, the virtual wired of the whole
/// room, and a line for each node whose box has something to show.
/// </summary>
[PluginMessage("wiredblueprints.described")]
public sealed record BlueprintDescribed(
    string Id,
    int Stacks,
    int RoomBoxes,
    ImmutableArray<NodeSummary> Summaries
) : IPluginMessage;

[PluginMessage("wiredblueprints.watch")]
public sealed record WatchBlueprint(string Id) : IPluginMessage;

public sealed record NodeActivity(string NodeId, int Count);

[PluginMessage("wiredblueprints.activity")]
public sealed record BlueprintActivity(string Id, ImmutableArray<NodeActivity> Nodes)
    : IPluginMessage;

[PluginMessage("wiredblueprints.test")]
public sealed record TestBlueprintNode(string Id, string NodeId) : IPluginMessage;

[PluginMessage("wiredblueprints.tested")]
public sealed record BlueprintTested(string Id, string NodeId, bool Started) : IPluginMessage;
