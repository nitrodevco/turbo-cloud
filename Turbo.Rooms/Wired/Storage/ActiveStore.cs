using Turbo.Primitives.Rooms.Wired.Variable;

namespace Turbo.Rooms.Wired.Storage;

/// <summary>
/// Finds the store a key's values live in: one per furni, one per avatar, one for the room.
/// It only routes. Reading and writing go through the variable box, which applies its flags
/// (<c>CanCreateAndDelete</c>, what it may bind to) and tells the room of the change; a
/// read/write surface here as well skipped all of that, and nothing called it.
/// </summary>
public abstract class ActiveStore
{
    /// <summary>
    /// The store the key's holder keeps its values in. A holder that has none yet gets one only
    /// when <paramref name="create"/> asks for it (a give): a read finds nothing there either, and
    /// one made for every read gave each furni a selector or a furni fx walked past an empty store.
    /// </summary>
    public abstract bool TryGetStore(WiredVariableKey key, bool create, out KeyValueStore? store);

    /// <summary>Drops every value of one variable from every store here (its box was picked up).</summary>
    public abstract void RemoveVariable(WiredVariableId variableId);
}
