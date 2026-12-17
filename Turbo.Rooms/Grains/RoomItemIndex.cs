using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Grains;

/// <summary>
/// Every floor and wall item in the room, by id and by what its logic is. Items come, go and
/// change logic only through here, so <see cref="LogicsOf{T}"/> knows every one of them without
/// looking through the room. An item that is leaving is still here while its logic detaches.
/// </summary>
internal sealed class RoomItemIndex : IReadOnlyDictionary<RoomObjectId, IRoomItem>
{
    private readonly Dictionary<RoomObjectId, IRoomItem> _items = [];

    // When each item came in, counted up: the dictionary gives a new item the place of one that left.
    private readonly Dictionary<RoomObjectId, long> _arrivals = [];
    private long _lastArrival;

    // One list per type asked for, made the first time it is.
    private readonly Dictionary<Type, LogicList> _logics = [];

    /// <summary>Counts up each time an item comes, leaves or is given another logic.</summary>
    public long Version { get; private set; }

    public int Count => _items.Count;

    public Dictionary<RoomObjectId, IRoomItem>.KeyCollection Keys => _items.Keys;

    public Dictionary<RoomObjectId, IRoomItem>.ValueCollection Values => _items.Values;

    public IRoomItem this[RoomObjectId id] => _items[id];

    IEnumerable<RoomObjectId> IReadOnlyDictionary<RoomObjectId, IRoomItem>.Keys => Keys;

    IEnumerable<IRoomItem> IReadOnlyDictionary<RoomObjectId, IRoomItem>.Values => Values;

    public bool ContainsKey(RoomObjectId id) => _items.ContainsKey(id);

    public bool TryGetValue(RoomObjectId id, [MaybeNullWhen(false)] out IRoomItem item) =>
        _items.TryGetValue(id, out item);

    /// <summary>
    /// Every logic in the room that is a <typeparamref name="T"/>: a class, a base class or an
    /// interface for something furni can do. They are in the order their items came into the room.
    /// The answer does not change when the room does, so it can be walked while items come and go.
    /// </summary>
    public ImmutableArray<T> LogicsOf<T>()
        where T : class
    {
        if (!_logics.TryGetValue(typeof(T), out var list))
        {
            list = new LogicList<T>();

            foreach (var item in _items.Values.OrderBy(x => _arrivals[x.ObjectId]))
                list.Add(item.Logic);

            _logics[typeof(T)] = list;
        }

        return ((LogicList<T>)list).All;
    }

    /// <summary>Takes an item in. It has its logic already: without one it could not be found by it.</summary>
    public void Add(IRoomItem item)
    {
        ArgumentNullException.ThrowIfNull(item.Logic);

        _items.Add(item.ObjectId, item);
        _arrivals.Add(item.ObjectId, ++_lastArrival);

        foreach (var list in _logics.Values)
            list.Add(item.Logic);

        Version++;
    }

    public bool Remove(RoomObjectId id)
    {
        if (!_items.Remove(id, out var item))
            return false;

        _arrivals.Remove(id);

        foreach (var list in _logics.Values)
            list.Remove(item.Logic);

        Version++;

        return true;
    }

    /// <summary>Gives an item in the room another logic (a plugin's, after it reloaded).</summary>
    public void SetLogic(IRoomItem item, IRoomObjectLogic logic)
    {
        item.SetLogic(logic);

        // Made again in order when next asked for, so the item keeps its place.
        ForgetLists();

        Version++;
    }

    /// <summary>
    /// Forgets the lists <see cref="LogicsOf{T}"/> keeps, which are made again when asked for. A
    /// plugin's furni may have asked for a type of its own, and a list kept for it would keep the
    /// plugin from unloading.
    /// </summary>
    public void ForgetLists() => _logics.Clear();

    public IEnumerator<KeyValuePair<RoomObjectId, IRoomItem>> GetEnumerator() =>
        _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private abstract class LogicList
    {
        public abstract void Add(IRoomObjectLogic logic);

        public abstract void Remove(IRoomObjectLogic logic);
    }

    private sealed class LogicList<T> : LogicList
        where T : class
    {
        private readonly List<T> _logics = [];

        // Null once the list changed, until it is asked for again.
        private ImmutableArray<T>? _all;

        public ImmutableArray<T> All => _all ??= [.. _logics];

        public override void Add(IRoomObjectLogic logic)
        {
            if (logic is not T match)
                return;

            _logics.Add(match);
            _all = null;
        }

        public override void Remove(IRoomObjectLogic logic)
        {
            if (logic is T match && _logics.Remove(match))
                _all = null;
        }
    }
}
