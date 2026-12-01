using System;
using Turbo.Primitives.Rooms.Wired.Variable;

namespace Turbo.Rooms.Wired.Storage;

/// <summary>What room variables hold: one store, on the room's clock.</summary>
public sealed class RoomActiveStore(TimeProvider clock) : ActiveStore
{
    private readonly KeyValueStore _vars = new() { Clock = clock };

    public override void RemoveVariable(WiredVariableId variableId) =>
        _vars.RemoveVariable(variableId);

    public override bool TryGetStore(WiredVariableKey key, bool create, out KeyValueStore? store)
    {
        store = _vars;

        return true;
    }
}
