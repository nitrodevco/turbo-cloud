using System;
using System.Collections.Generic;
using Turbo.Primitives.Rooms;
using Turbo.Runtime;

namespace Turbo.Rooms;

/// <summary>
/// Copy-on-write, so a room mid-publish keeps iterating the set it read and never sees a
/// half-changed list.
/// </summary>
public sealed class RoomEventListenerRegistry : IRoomEventListenerRegistry
{
    private readonly CopyOnWriteList<IRoomEventListener> _listeners = new();

    public IReadOnlyList<IRoomEventListener> Listeners => _listeners.Items;

    public IDisposable Register(IEnumerable<IRoomEventListener> listeners) =>
        _listeners.Add(listeners);
}
