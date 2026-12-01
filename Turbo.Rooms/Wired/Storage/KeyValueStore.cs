using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;

namespace Turbo.Rooms.Wired.Storage;

/// <summary>
/// Variable values by key, with when each was created and last written. Keyed by the
/// <see cref="WiredVariableKey"/> itself: every read of a holder used to format the key's text
/// two to four times (a selector over the room's furni did that for each furni). The text is what
/// a permanent store is saved under, and only saving and loading build it
/// (<see cref="StorageKeyDictionaryConverter{TValue}"/>).
/// </summary>
public sealed class KeyValueStore : IWiredVariableStore
{
    [JsonConverter(typeof(StorageKeyDictionaryConverter<WiredVariableValue>))]
    public Dictionary<WiredVariableKey, WiredVariableValue> Store { get; set; } = [];

    /// <summary>Creation and last write times per key, for the variable age wired.</summary>
    [JsonConverter(typeof(StorageKeyDictionaryConverter<WiredVariableTimestamps>))]
    public Dictionary<WiredVariableKey, WiredVariableTimestamps> Timestamps { get; set; } = [];

    private Action? _onChanged;

    public void SetAction(Action? onChanged) => _onChanged = onChanged;

    /// <summary>
    /// The store this one was started from, whose variables it shares: a signalled stack's context
    /// sees and changes its sender's context variables, and so does every other stack the same
    /// sender signalled. Only a variable given here (a new one, or "Override existing variable")
    /// is this store's own and hides the sender's (Wired Faculty variables-info #18, "Context
    /// Variables - Lifetime": they work "just like variables in coding, with scopes").
    /// </summary>
    [JsonIgnore]
    public KeyValueStore? Parent { get; init; }

    /// <summary>
    /// The clock a value's creation and write times are read from: the room's, set by the room
    /// when it creates or loads the store, and shared by every scope started from it.
    /// </summary>
    [JsonIgnore]
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>A scope inside this one, for a stack this execution starts.</summary>
    public KeyValueStore CreateChild() => new() { Parent = this, Clock = Clock };

    /// <summary>The store in this scope chain that holds the variable, nearest first.</summary>
    private KeyValueStore? Owner(in WiredVariableKey key)
    {
        for (var store = this; store is not null; store = store.Parent)
        {
            if (store.Store.ContainsKey(key))
                return store;
        }

        return null;
    }

    public bool ContainsKey(WiredVariableKey key) => Owner(key) is not null;

    public bool TryGetValue(in WiredVariableKey key, out WiredVariableValue value)
    {
        for (var store = this; store is not null; store = store.Parent)
        {
            if (store.Store.TryGetValue(key, out value))
                return true;
        }

        value = default;

        return false;
    }

    public Task<bool> GiveValueAsync(
        WiredVariableKey key,
        WiredVariableValue value,
        bool replace = false
    )
    {
        var existed = Owner(key) is not null;

        if (existed && !replace)
            return Task.FromResult(false);

        Store[key] = value;
        // A give creates the variable on its holder, an overwriting one too: official wired restarts
        // its creation time, which is what "Time Utilities" reads as the moment it was given.
        Stamp(key, true);

        MarkDirty();

        return Task.FromResult(true);
    }

    public Task<bool> SetValueAsync(
        IWiredExecutionContext ctx,
        WiredVariableKey key,
        WiredVariableValue value
    )
    {
        if (Owner(key) is not { } owner)
            return Task.FromResult(false);

        owner.Store[key] = value;
        owner.Stamp(key, false);

        owner.MarkDirty();

        return Task.FromResult(true);
    }

    public bool TryGetTimestamps(
        in WiredVariableKey key,
        out long createdAtMs,
        out long updatedAtMs
    )
    {
        createdAtMs = 0;
        updatedAtMs = 0;

        if (Owner(key) is not { } owner)
            return false;

        if (!owner.Timestamps.TryGetValue(key, out var stamps))
            return true;

        createdAtMs = stamps.CreatedAtMs;
        updatedAtMs = stamps.UpdatedAtMs;

        return true;
    }

    public bool RemoveValue(WiredVariableKey key)
    {
        if (Owner(key) is not { } owner || !owner.Store.Remove(key))
            return false;

        owner.Timestamps.Remove(key);

        owner.MarkDirty();

        return true;
    }

    /// <summary>
    /// Drops every value of one variable, whoever holds it, in this store alone (not the scope
    /// it was started from). How many there were.
    /// </summary>
    public int RemoveVariable(WiredVariableId variableId)
    {
        var removed = 0;

        foreach (var key in Store.Keys)
        {
            if (key.VariableId != variableId)
                continue;

            Store.Remove(key);
            Timestamps.Remove(key);
            removed++;
        }

        if (removed > 0)
            MarkDirty();

        return removed;
    }

    private void Stamp(in WiredVariableKey key, bool created)
    {
        var now = Clock.GetUtcNow().ToUnixTimeMilliseconds();

        if (created || !Timestamps.TryGetValue(key, out var stamps))
            Timestamps[key] = new WiredVariableTimestamps(now, now);
        else
            Timestamps[key] = stamps with { UpdatedAtMs = now };
    }

    private void MarkDirty()
    {
        _onChanged?.Invoke();
    }
}
