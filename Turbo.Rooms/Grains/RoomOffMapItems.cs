using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;

namespace Turbo.Rooms.Grains;

/// <summary>
/// Floor items that are in the room and on no tile of it: nobody is sent them, nothing walks on
/// or selects them. Each stands on an off-map stack, named by a negative
/// id where a tile's is its index, lowest first. Whoever asks the room for an item
/// by id, or for the items of a stack, finds them; whoever lists the room's furni does not.
/// </summary>
public sealed class RoomOffMapItems
{
    private readonly Dictionary<RoomObjectId, (IRoomFloorItem Item, int StackId)> _items = [];
    private readonly Dictionary<int, List<IRoomFloorItem>> _stacks = [];
    private readonly Dictionary<Type, object> _logics = [];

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

    /// <summary>The items of a stack, lowest first; none for a stack nothing stands on.</summary>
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

    /// <summary>
    /// Every logic off the map that is a <typeparamref name="T"/>, lowest id first. The answer
    /// does not change when the items do, so it can be walked while they come and go.
    /// </summary>
    public ImmutableArray<T> LogicsOf<T>()
        where T : class
    {
        if (_items.Count == 0)
            return [];

        if (_logics.TryGetValue(typeof(T), out var cached))
            return (ImmutableArray<T>)cached;

        var builder = ImmutableArray.CreateBuilder<T>();

        foreach (var entry in _items.Values.OrderBy(x => x.Item.ObjectId))
        {
            if (entry.Item.Logic is T logic)
                builder.Add(logic);
        }

        var logics = builder.ToImmutable();

        _logics[typeof(T)] = logics;

        return logics;
    }

    /// <summary>
    /// An item's place in its stack. It is kept as the item's height, which is what orders a
    /// stack on the map and off it.
    /// </summary>
    public static int PositionOf(IRoomFloorItem item) => (int)Math.Round(item.Z.Value * 100);

    public static void SetPosition(IRoomFloorItem item, int position) =>
        item.SetPositionZ(Altitude.FromInt(position));

    /// <summary>The place above everything a stack holds.</summary>
    public int NextPositionOn(int stackId)
    {
        var next = 0;

        foreach (var item in OnStack(stackId))
            next = Math.Max(next, PositionOf(item) + 1);

        return next;
    }

    public bool TryAdd(int stackId, IRoomFloorItem item)
    {
        if (!IsStackId(stackId) || !_items.TryAdd(item.ObjectId, (item, stackId)))
            return false;

        if (!_stacks.TryGetValue(stackId, out var stack))
            _stacks[stackId] = stack = [];

        // Kept in the stack's order, whatever order they came in.
        var index = stack.FindIndex(x => PositionOf(x) > PositionOf(item));

        stack.Insert(index < 0 ? stack.Count : index, item);
        _logics.Clear();
        Version++;

        return true;
    }

    /// <summary>Stands an item at a place of a stack, its own or another.</summary>
    public bool Move(RoomObjectId id, int stackId, int position)
    {
        if (!IsStackId(stackId) || !_items.TryGetValue(id, out var entry))
            return false;

        Remove(id);
        SetPosition(entry.Item, position);

        return TryAdd(stackId, entry.Item);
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

        _logics.Clear();
        Version++;

        return true;
    }
}
