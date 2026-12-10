using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Networking.Extensions;
using Turbo.Primitives.Packets;

namespace Turbo.Plugins;

/// <summary>
/// What one plugin load registered in the protocol (<see cref="IExtensionPacketRegistry"/>), so
/// the admin panel can say which plugin owns a capability or header. Registrations come and go
/// with the plugin's own handles: disposing one forgets it here too.
/// </summary>
internal sealed class PluginExtensions
{
    private readonly ConcurrentDictionary<string, byte> _capabilities = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<int, byte> _incoming = new();
    private readonly ConcurrentDictionary<int, byte> _outgoing = new();

    public ImmutableArray<string> Capabilities =>
        [.. _capabilities.Keys.Order(StringComparer.Ordinal)];

    public ImmutableArray<int> IncomingHeaders => [.. _incoming.Keys.Order()];

    public ImmutableArray<int> OutgoingHeaders => [.. _outgoing.Keys.Order()];

    /// <summary>
    /// The registry as the plugin <paramref name="owner"/> sees it: the host's, noting what it
    /// adds and refusing a packet name that is not the plugin's own.
    /// </summary>
    public IExtensionPacketRegistry Wrap(IExtensionPacketRegistry inner, string owner) =>
        new RecordingRegistry(inner, this, owner);

    private static IDisposable Track<TKey>(
        ConcurrentDictionary<TKey, byte> set,
        TKey key,
        IDisposable registration
    )
        where TKey : notnull
    {
        set[key] = 0;

        return new Registration(registration, () => set.TryRemove(key, out _));
    }

    private sealed class Registration(IDisposable inner, Action forget) : IDisposable
    {
        public void Dispose()
        {
            inner.Dispose();
            forget();
        }
    }

    private sealed class RecordingRegistry(
        IExtensionPacketRegistry inner,
        PluginExtensions extensions,
        string owner
    ) : IExtensionPacketRegistry
    {
        public ImmutableDictionary<string, int> Headers => inner.Headers;

        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public IDisposable RegisterParser(string name, IParser parser)
        {
            RequireOwnName(name);

            var registration = inner.RegisterParser(name, parser);

            return Track(extensions._incoming, HeaderOf(name), registration);
        }

        public IDisposable RegisterSerializer(
            string name,
            Type composerType,
            Func<int, ISerializer> serializer
        )
        {
            RequireOwnName(name);

            var registration = inner.RegisterSerializer(name, composerType, serializer);

            return Track(extensions._outgoing, HeaderOf(name), registration);
        }

        public IDisposable RegisterCapability(string name) =>
            Track(extensions._capabilities, name, inner.RegisterCapability(name));

        public bool TryGetParser(int header, out IParser parser) =>
            inner.TryGetParser(header, out parser);

        public bool TryGetSerializer(Type composerType, out ISerializer serializer) =>
            inner.TryGetSerializer(composerType, out serializer);

        public bool HasCapability(string name) => inner.HasCapability(name);

        public bool TryGetHeader(string name, out int header) =>
            inner.TryGetHeader(name, out header);

        // The rule a plugin's named messages follow (IPluginMessageDirectory.Register): one
        // plugin cannot take a name another would use.
        private void RequireOwnName(string name)
        {
            ArgumentException.ThrowIfNullOrEmpty(name);

            if (!name.StartsWith(owner + ".", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException(
                    $"Packet \"{name}\" must start with the plugin's key and a dot: \"{owner}.\".",
                    nameof(name)
                );
        }

        private int HeaderOf(string name) => inner.TryGetHeader(name, out var header) ? header : 0;
    }
}
