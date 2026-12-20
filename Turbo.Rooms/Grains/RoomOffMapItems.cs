using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;

namespace Turbo.Rooms.Grains;

/// <summary>
/// Floor items that are in the room and on no tile of it: nobody is sent them, nothing walks on
/// or selects them, and no row holds them. Each stands on an off-map stack, named by a negative
/// id where a tile's is its index, in the order it was added. Whoever asks the room for an item
/// by id, or for the items of a stack, finds them; whoever lists the room's furni does not.
/// </summary>
public sealed class RoomOffMapItems
{
    private readonly Dictionary<RoomObjectId, (IRoomFloorItem Item, int StackId)> _items = [];
    private readonly Dictionary<int, List<IRoomFloorItem>> _stacks = [];

    /// <summary>Counts up each time an item is added or removed.</summary>
    public long Version { get; private set; }

    public int Count => _items.Count;

    /// <summary>Whether <paramref name="stackId"/> names an off-map stack rather than a tile.</summary>
    public static bool IsStackId(int stackId) => stackId < 0;

    public bool ContainsKey(RoomObjectId id) => _items.ContainsKey(id);

    public bool TryGetValue(RoomObjectId id, [NotNullWhen(true)] out IRoomFloorItem? item)
    {
        if (_items.TryGetValue(id, out var entry))
        {
            item = entry.Item;

            return true;
        }

        item = null;

        return false;
    }

    /// <summary>The stack an item stands on; null for an item that is not off the map.</summary>
    public int? StackOf(RoomObjectId id) =>
        _items.TryGetValue(id, out var entry) ? entry.StackId : null;

    /// <summary>The items of a stack, first added first; none for a stack nothing stands on.</summary>
    public IReadOnlyList<IRoomFloorItem> OnStack(int stackId) =>
        _stacks.TryGetValue(stackId, out var stack) ? stack : [];

    public IEnumerable<int> StackIds => _stacks.Keys;

    public IEnumerable<IRoomFloorItem> Items
    {
        get
        {
            foreach (var entry in _items.Values)
                yield return entry.Item;
        }
    }

    public bool TryAdd(int stackId, IRoomFloorItem item)
    {
        if (!IsStackId(stackId) || !_items.TryAdd(item.ObjectId, (item, stackId)))
            return false;

        if (!_stacks.TryGetValue(stackId, out var stack))
            _stacks[stackId] = stack = [];

        stack.Add(item);
        Version++;

        return true;
    }

    public bool Remove(RoomObjectId id)
    {
        if (!_items.Remove(id, out var entry))
            return false;

        if (_stacks.TryGetValue(entry.StackId, out var stack))
        {
            stack.Remove(entry.Item);

            if (stack.Count == 0)
                _stacks.Remove(entry.StackId);
        }

        Version++;

        return true;
    }
}
