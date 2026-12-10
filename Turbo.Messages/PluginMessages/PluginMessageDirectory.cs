using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Networking.Extensions;
using Turbo.Primitives.Plugins.Messages;
using Turbo.Primitives.Plugins.Messages.Snapshots;
using Turbo.Runtime;

namespace Turbo.Messages.PluginMessages;

/// <summary>
/// The plugins' named messages and the parser each one's header reads with. The header is the
/// one <see cref="IExtensionPacketRegistry"/> gives the name, as for a packet a plugin reads and
/// writes itself; those are listed beside the messages, without a schema, so a client learns
/// every plugin packet's header from the one list.
/// </summary>
internal sealed class PluginMessageDirectory : IPluginMessageDirectory
{
    private readonly IExtensionPacketRegistry _extensions;
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _live = [with(StringComparer.Ordinal)];
    private ImmutableArray<PluginMessageSnapshot> _messages = [];
    private bool _registering;
    private int _held;
    private bool _owed;

    public PluginMessageDirectory(IExtensionPacketRegistry extensions)
    {
        _extensions = extensions;
        _extensions.Changed += OnPacketsChanged;

        Rebuild();
    }

    public ImmutableArray<PluginMessageSnapshot> Messages => _messages;

    public event Action? Changed;

    public IDisposable Hold()
    {
        lock (_gate)
            _held++;

        return new ActionDisposable(() =>
        {
            bool tell;

            lock (_gate)
            {
                tell = --_held == 0 && _owed;

                if (tell)
                    _owed = false;
            }

            if (tell)
                Changed?.Invoke();
        });
    }

    public bool TryGetHeader(string name, out int header)
    {
        lock (_gate)
        {
            header = _live.TryGetValue(name, out var entry) ? entry.Header : 0;

            return header != 0;
        }
    }

    public IDisposable Register(string owner, IReadOnlyCollection<Type> messageTypes)
    {
        ArgumentException.ThrowIfNullOrEmpty(owner);
        ArgumentNullException.ThrowIfNull(messageTypes);

        var schemas = messageTypes.Select(PluginMessageSchema.For).ToList();

        foreach (var schema in schemas)
        {
            if (!schema.Name.StartsWith(owner + ".", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException(
                    $"Plugin message \"{schema.Name}\" ({schema.Type.Name}) must start with the plugin's key and a dot: \"{owner}.\".",
                    nameof(messageTypes)
                );
        }

        var added = new List<Entry>();
        var parsers = new CompositeDisposable();

        lock (_gate)
        {
            _registering = true;

            try
            {
                foreach (var schema in schemas)
                {
                    if (_live.TryGetValue(schema.Name, out var other))
                        throw new InvalidOperationException(
                            $"Plugin message \"{schema.Name}\" is already registered by {other.Owner}."
                        );

                    parsers.Add(
                        _extensions.RegisterParser(schema.Name, new PluginMessageParser(schema))
                    );

                    if (!_extensions.TryGetHeader(schema.Name, out var header))
                        throw new InvalidOperationException(
                            $"Plugin message \"{schema.Name}\" was given no header."
                        );

                    var entry = new Entry(owner, schema, header);

                    _live[schema.Name] = entry;
                    added.Add(entry);
                }
            }
            catch
            {
                foreach (var entry in added)
                    _live.Remove(entry.Schema.Name);

                parsers.Dispose();

                throw;
            }
            finally
            {
                _registering = false;
            }

            Rebuild();
        }

        if (added.Count > 0)
            Tell();

        return new ActionDisposable(() =>
        {
            lock (_gate)
            {
                foreach (var entry in added)
                {
                    if (_live.TryGetValue(entry.Schema.Name, out var live) && live == entry)
                        _live.Remove(entry.Schema.Name);
                }

                _registering = true;

                try
                {
                    parsers.Dispose();
                }
                finally
                {
                    _registering = false;
                }

                Rebuild();
            }

            if (added.Count > 0)
                Tell();
        });
    }

    // A plugin's own packet came or went. This directory's own parsers raise it too, inside
    // Register and its handle, which rebuild and tell once for all of them.
    private void OnPacketsChanged()
    {
        lock (_gate)
        {
            if (_registering)
                return;

            Rebuild();
        }

        Tell();
    }

    // Raises Changed, or notes that it is owed while a load or an unload holds it back.
    private void Tell()
    {
        lock (_gate)
        {
            if (_held > 0)
            {
                _owed = true;

                return;
            }
        }

        Changed?.Invoke();
    }

    private void Rebuild() =>
        _messages = [
            .. _live
                .Values.Select(x => new PluginMessageSnapshot
                {
                    Name = x.Schema.Name,
                    Header = x.Header,
                    Schema = x.Schema.Json,
                })
                .Concat(
                    _extensions
                        .Headers.Where(x => !_live.ContainsKey(x.Key))
                        .Select(x => new PluginMessageSnapshot
                        {
                            Name = x.Key,
                            Header = x.Value,
                            Schema = string.Empty,
                        })
                )
                .OrderBy(x => x.Name, StringComparer.Ordinal),
        ];

    private sealed record Entry(string Owner, PluginMessageSchema Schema, int Header);
}
