using System.Collections.Generic;

namespace WiredBlueprints;

/// <summary>
/// Where a room's blueprints are kept: the drawing only (nodes, wires, where they sit). What a
/// blueprint runs is the virtual wired it built, which the room saves itself.
/// </summary>
public interface IBlueprintStore
{
    IReadOnlyList<BlueprintGraph> In(int roomId);

    BlueprintGraph? Find(int roomId, string id);

    void Save(int roomId, BlueprintGraph graph);

    bool Remove(int roomId, string id);
}
