using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace WiredBlueprints;

/// <summary>
/// Blueprints kept for as long as the plugin is loaded. A restart keeps what they built (the
/// room's virtual wired) and loses the drawings; a table of the plugin's own replaces this with
/// the editor.
/// </summary>
public sealed class MemoryBlueprintStore : IBlueprintStore
{
    private readonly ConcurrentDictionary<
        int,
        ConcurrentDictionary<string, BlueprintGraph>
    > _rooms = new();

    public IReadOnlyList<BlueprintGraph> In(int roomId) =>
        _rooms.TryGetValue(roomId, out var graphs)
            ? [.. graphs.Values.OrderBy(x => x.Name).ThenBy(x => x.Id)]
            : [];

    public BlueprintGraph? Find(int roomId, string id) =>
        _rooms.TryGetValue(roomId, out var graphs) && graphs.TryGetValue(id, out var graph)
            ? graph
            : null;

    public void Save(int roomId, BlueprintGraph graph) =>
        _rooms.GetOrAdd(roomId, _ => new())[graph.Id] = graph;

    public bool Remove(int roomId, string id) =>
        _rooms.TryGetValue(roomId, out var graphs) && graphs.TryRemove(id, out _);
}
