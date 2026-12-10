using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Networking.Capabilities;
using Turbo.Primitives.Networking.Extensions;
using Turbo.Primitives.Packets;
using Turbo.Runtime;

namespace Turbo.Networking.Extensions;

/// <summary>
/// The plugins' packets by name. A name's header is the one it had before in this process when
/// that is still free, else the highest free header of the plugin space that no other name had (so
/// an unloaded plugin's names find theirs again), else the highest free one.
/// </summary>
public sealed class ExtensionPacketRegistry : IExtensionPacketRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Named> _live = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, int> _given = [with(StringComparer.Ordinal)];
    private readonly ConcurrentDictionary<int, IParser> _parsers = new();
    private readonly ConcurrentDictionary<Type, ISerializer> _serializers = new();
    private readonly ConcurrentDictionary<string, object> _capabilities = new(
        StringComparer.Ordinal
    );
    private ImmutableDictionary<string, int> _headers = ImmutableDictionary.Create<string, int>(
        StringComparer.Ordinal
    );

    public ImmutableDictionary<string, int> Headers => _headers;

    public event Action? Changed;

    public IDisposable RegisterParser(string name, IParser parser)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(parser);

        return Register(
            name,
            named =>
            {
                if (named.Parser is not null)
                    throw new InvalidOperationException($"\"{name}\" already has a parser.");

                named.Parser = parser;
                _parsers[named.Header] = parser;
            },
            named =>
            {
                if (!ReferenceEquals(named.Parser, parser))
                    return;

                named.Parser = null;
                _parsers.TryRemove(new KeyValuePair<int, IParser>(named.Header, parser));
            }
        );
    }

    public IDisposable RegisterSerializer(
        string name,
        Type composerType,
        Func<int, ISerializer> serializer
    )
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(composerType);
        ArgumentNullException.ThrowIfNull(serializer);

        ISerializer? built = null;

        return Register(
            name,
            named =>
            {
                if (named.Serializer is not null)
                    throw new InvalidOperationException($"\"{name}\" already has a serializer.");

                built = serializer(named.Header)
                    ?? throw new ArgumentException(
                        $"\"{name}\" was given no serializer.",
                        nameof(serializer)
                    );

                if (built.Header != named.Header)
                    throw new ArgumentException(
                        $"The serializer of \"{name}\" writes header {built.Header}, not the {named.Header} it was handed.",
                        nameof(serializer)
                    );

                if (!_serializers.TryAdd(composerType, built))
                    throw new InvalidOperationException(
                        $"{composerType.Name} already has a serializer."
                    );

                named.Serializer = built;
            },
            named =>
            {
                if (built is null || !ReferenceEquals(named.Serializer, built))
                    return;

                named.Serializer = null;
                _serializers.TryRemove(new KeyValuePair<Type, ISerializer>(composerType, built));
            }
        );
    }

    public IDisposable RegisterCapability(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        if (ClientCapabilities.SUPPORTED.ContainsKey(name))
            throw new ArgumentException($"\"{name}\" is a core capability.", nameof(name));

        var marker = new object();

        if (!_capabilities.TryAdd(name, marker))
            throw new InvalidOperationException($"Capability \"{name}\" already exists.");

        // Disposing removes the entry only while it is still the one added here.
        return new ActionDisposable(() =>
            _capabilities.TryRemove(new KeyValuePair<string, object>(name, marker))
        );
    }

    public bool TryGetParser(int header, out IParser parser) =>
        _parsers.TryGetValue(header, out parser!);

    public bool TryGetSerializer(Type composerType, out ISerializer serializer) =>
        _serializers.TryGetValue(composerType, out serializer!);

    public bool HasCapability(string name) => _capabilities.ContainsKey(name);

    public bool TryGetHeader(string name, out int header) => _headers.TryGetValue(name, out header);

    /// <summary>
    /// Adds one half of <paramref name="name"/> under the gate, giving the name a header first
    /// when it has neither half yet; the handle takes that half away, and the name with its last.
    /// </summary>
    private ActionDisposable Register(string name, Action<Named> add, Action<Named> remove)
    {
        Named named;
        bool first;

        lock (_gate)
        {
            first = !_live.TryGetValue(name, out named!);

            if (first)
                named = new Named(NextHeader(name));

            // A refused half leaves a name that was not there before out of the table.
            add(named);

            if (first)
            {
                _live[name] = named;
                _given[name] = named.Header;
                _headers = _headers.SetItem(name, named.Header);
            }
        }

        if (first)
            Changed?.Invoke();

        return new ActionDisposable(() =>
        {
            bool last;

            lock (_gate)
            {
                remove(named);

                last =
                    named.Parser is null
                    && named.Serializer is null
                    && _live.TryGetValue(name, out var live)
                    && ReferenceEquals(live, named);

                if (last)
                {
                    _live.Remove(name);
                    _headers = _headers.Remove(name);
                }
            }

            if (last)
                Changed?.Invoke();
        });
    }

    private int NextHeader(string name)
    {
        var taken = _live.Values.Select(x => x.Header).ToHashSet();

        if (_given.TryGetValue(name, out var before) && !taken.Contains(before))
            return before;

        var givenBefore = _given.Values.ToHashSet();

        return FirstFree(taken, givenBefore)
            ?? FirstFree(taken, [])
            ?? throw new InvalidOperationException("No plugin header is free for another packet.");
    }

    private static int? FirstFree(HashSet<int> taken, HashSet<int> avoided)
    {
        for (
            var header = ExtensionPackets.LAST_PLUGIN_HEADER;
            header >= ExtensionPackets.FIRST_PLUGIN_HEADER;
            header--
        )
        {
            if (
                ExtensionPackets.IsPluginHeader(header)
                && !taken.Contains(header)
                && !avoided.Contains(header)
            )
                return header;
        }

        return null;
    }

    /// <summary>One name while it has a parser or a serializer.</summary>
    private sealed class Named(int header)
    {
        public int Header { get; } = header;

        public IParser? Parser { get; set; }

        public ISerializer? Serializer { get; set; }
    }
}
