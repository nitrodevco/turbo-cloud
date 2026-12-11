using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Networking.Enums;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol;

/// <summary>
/// The protocol the server speaks: the packets registered in <see cref="PacketTables"/>, under
/// the headers the hotel's stored manifest gives them. Until <see cref="ReloadAsync"/> has read
/// that manifest it speaks the default ids. Rotated ids wait in the pending slot until
/// <see cref="ActivatePendingAsync"/> makes them the hotel's own.
/// </summary>
internal sealed class PacketProtocol(
    IPacketManifestStore store,
    TimeProvider timeProvider,
    ILogger<IPacketProtocol> logger
) : IPacketProtocol
{
    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly IPacketManifestStore _store = store;
    private readonly ILogger<IPacketProtocol> _logger = logger;

    // Replaced whole, so a packet is read and written by one map's tables or the next one's.
    private PacketTables _tables = new(PacketIdMap.Default);

    // One change to the stored manifests at a time: a rotation never lands under an activation.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public string Revision => Volatile.Read(ref _tables).Ids.Revision;

    public PacketManifest Manifest => Volatile.Read(ref _tables).Ids.ToManifest();

    public IDictionary<int, IParser> Parsers => Volatile.Read(ref _tables).Parsers;

    public IDictionary<Type, ISerializer> Serializers => Volatile.Read(ref _tables).Serializers;

    public IReadOnlyDictionary<string, IReadOnlyDictionary<Type, ISerializer>> FeatureSerializers =>
        Volatile.Read(ref _tables).FeatureSerializers;

    public async Task<PacketManifest?> ReadPendingAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var stored = await _store
                .ReadAsync(PacketManifestSlot.Pending, ct)
                .ConfigureAwait(false);

            if (stored is null)
                return null;

            // Rotated before the server learned or lost a packet: a client is built with ids for
            // the packets the server knows now, and the same ones the next time it asks.
            var ids = PacketIdMap.Reconcile(stored, _timeProvider.GetUtcNow());

            if (ids.Matches(stored))
                return stored;

            var manifest = ids.ToManifest();

            await _store.WriteAsync(PacketManifestSlot.Pending, manifest, ct).ConfigureAwait(false);

            return manifest;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PacketManifest> RotateAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var manifest = PacketIdMap.Rotated(_timeProvider.GetUtcNow()).ToManifest();

            await _store.WriteAsync(PacketManifestSlot.Pending, manifest, ct).ConfigureAwait(false);

            _logger.LogInformation(
                "Packet ids rotated: revision {Revision} waits for a client built with it",
                manifest.Revision
            );

            return manifest;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> DiscardPendingAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            return await _store.DeleteAsync(PacketManifestSlot.Pending, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> ActivatePendingAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (!await _store.PromotePendingAsync(ct).ConfigureAwait(false))
                return false;

            await ReloadCoreAsync(ct).ConfigureAwait(false);

            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ReloadAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            await ReloadCoreAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ReloadCoreAsync(CancellationToken ct)
    {
        var stored = await _store.ReadAsync(PacketManifestSlot.Current, ct).ConfigureAwait(false);
        var ids = PacketIdMap.Reconcile(stored, _timeProvider.GetUtcNow());

        // Kept before it is spoken: ids drawn now and lost with this process would be drawn
        // again, differently, at the next start.
        if (stored is null || !ids.Matches(stored))
        {
            await _store
                .WriteAsync(PacketManifestSlot.Current, ids.ToManifest(), ct)
                .ConfigureAwait(false);

            if (stored is not null)
            {
                _logger.LogWarning(
                    "The packets the server knows have changed: revision {Previous} is now {Revision}. A client built with the old manifest is disconnected at its hello",
                    stored.Revision,
                    ids.Revision
                );
            }
        }

        var tables = new PacketTables(ids);

        Volatile.Write(ref _tables, tables);

        _logger.LogInformation(
            "Protocol revision {Revision}: {Parsers} packets read, {Serializers} written",
            ids.Revision,
            tables.Parsers.Count,
            tables.Serializers.Count
        );
    }
}
