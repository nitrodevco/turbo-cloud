using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Turbo.Runtime;

/// <summary>
/// What a plugin's load adds to and its unload takes from while the hotel reads it: adding or
/// removing builds a new array, so whoever is going through <see cref="Items"/> keeps the set they
/// read and never sees a half-changed one.
/// </summary>
public sealed class CopyOnWriteList<T>
    where T : class
{
    private readonly Lock _gate = new();
    private volatile T[] _items = [];

    /// <summary>The items added now, in the order they were. Never mutated.</summary>
    public IReadOnlyList<T> Items => _items;

    /// <summary>Adds <paramref name="items"/>; disposing the result removes exactly those, once.</summary>
    public IDisposable Add(IEnumerable<T> items)
    {
        var batch = items.ToArray();

        lock (_gate)
            _items = [.. _items, .. batch];

        return new ActionDisposable(() =>
        {
            lock (_gate)
                _items = [.. _items.Where(x => !batch.Any(added => ReferenceEquals(added, x)))];
        });
    }
}
