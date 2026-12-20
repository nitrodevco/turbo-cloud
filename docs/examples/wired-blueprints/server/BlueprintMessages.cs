using System.Collections.Immutable;
using Turbo.Primitives.Plugins.Messages;

namespace WiredBlueprints;

// The named messages between the plugin and its editor (docs/plugin-messages.md). A blueprint
// travels as JSON (BlueprintJson): the editor draws it, the server only reads it to build.

/// <summary>Client to server: "show me the blueprints of the room I am in".</summary>
[PluginMessage("wiredblueprints.open")]
public sealed record OpenBlueprints : IPluginMessage;

/// <summary>Server to client: every blueprint of the room, each as JSON.</summary>
[PluginMessage("wiredblueprints.list")]
public sealed record BlueprintList(ImmutableArray<string> Graphs) : IPluginMessage;

/// <summary>Client to server: keep this blueprint and build it in the room.</summary>
[PluginMessage("wiredblueprints.save")]
public sealed record SaveBlueprint(string Graph) : IPluginMessage;

/// <summary>Client to server: take this blueprint and everything it built out of the room.</summary>
[PluginMessage("wiredblueprints.delete")]
public sealed record DeleteBlueprint(string Id) : IPluginMessage;

/// <summary>
/// Server to client, after a save or a delete: the blueprint as it now is (its nodes carrying
/// the items that run them; empty when it was deleted), and why it could not be built as drawn.
/// With errors the room still runs what the last good build left.
/// </summary>
[PluginMessage("wiredblueprints.built")]
public sealed record BlueprintBuilt(string Id, string Graph, ImmutableArray<BlueprintError> Errors)
    : IPluginMessage;
