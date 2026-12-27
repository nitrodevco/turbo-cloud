using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Crypto;
using Turbo.Primitives.Networking.Enums;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol;

/// <summary>
/// The protocol the server speaks: the packets registered in <see cref="PacketTables"/>, under
/// the headers the hotel's stored manifest gives them. Until <see cref="ReloadAsync"/> has read
/// that manifest it speaks the default ids. Shuffled ids wait in the pending slot, with the key
/// pair made with them, until <see cref="ActivatePendingAsync"/> makes both the hotel's own.
/// </summary>
internal sealed class PacketProtocol(
    IPacketManifestStore store,
    IRsaKeyPairs keyPairs,
    TimeProvider timeProvider,
    ILogger<IPacketProtocol> logger
) : IPacketProtocol
{
    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly IPacketManifestStore _store = store;
    private readonly IRsaKeyPairs _keyPairs = keyPairs;
    private readonly ILogger<IPacketProtocol> _logger = logger;

    // Replaced whole, so a packet is read and written by one map's tables or the next one's.
    private PacketTables _tables = new(PacketIdMap.Default);
    private string? _keyPair;
    private bool _loaded;

    // One change to the stored manifests at a time: a shuffle never lands under an activation.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public string Revision => Volatile.Read(ref _tables).Ids.Revision;

    public PacketManifest Manifest => Volatile.Read(ref _tables).Ids.ToManifest();

    public string? KeyPair => Volatile.Read(ref _keyPair);

    public IDictionary<int, IParser> Parsers => Volatile.Read(ref _tables).Parsers;

    public IDictionary<Type, ISerializer> Serializers => Volatile.Read(ref _tables).Serializers;

    public IReadOnlyDictionary<string, IReadOnlyDictionary<Type, ISerializer>> FeatureSerializers =>
        Volatile.Read(ref _tables).FeatureSerializers;

    public async Task<PacketManifest?> ReadPendingAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            return (await ReadPendingCoreAsync(ct).ConfigureAwait(false))?.Manifest;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ClientManifest> ReadForClientAsync(bool waiting, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            // A key pair made now is written beside the ids in use, so they must be the stored ones.
            if (!_loaded)
                await ReloadCoreAsync(ct).ConfigureAwait(false);

            var pending = waiting ? await ReadPendingCoreAsync(ct).ConfigureAwait(false) : null;
            var slot = pending is null ? PacketManifestSlot.Current : PacketManifestSlot.Pending;
            var kept = pending ?? new StoredPacketManifest(Manifest, KeyPair);

            if (!_keyPairs.GivenToClients)
                return new ClientManifest(kept.Manifest, null);

            if (kept.KeyPair is null)
            {
                kept = kept with { KeyPair = _keyPairs.Create() };
                await _store.WriteAsync(slot, kept, ct).ConfigureAwait(false);

                // Clients without a key go on as they are, so the ids in use can be given one.
                if (slot == PacketManifestSlot.Current)
                    Volatile.Write(ref _keyPair, kept.KeyPair);

                _logger.LogInformation(
                    "Made an encryption key pair for the clients of revision {Revision}",
                    kept.Manifest.Revision
                );
            }

            return new ClientManifest(kept.Manifest, _keyPairs.PublicKeyOf(kept.KeyPair));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PacketManifest> ShuffleAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var manifest = PacketIdMap.Shuffled(_timeProvider.GetUtcNow()).ToManifest();
            var keyPair = _keyPairs.GivenToClients ? _keyPairs.Create() : null;

            await _store
                .WriteAsync(
                    PacketManifestSlot.Pending,
                    new StoredPacketManifest(manifest, keyPair),
                    ct
                )
                .ConfigureAwait(false);

            _logger.LogInformation(
                "Packet ids shuffled {WithKey}: revision {Revision} waits for a client that has it",
                keyPair is null ? "without an encryption key" : "with a new encryption key",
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

    private async Task<StoredPacketManifest?> ReadPendingCoreAsync(CancellationToken ct)
    {
        var stored = await _store.ReadAsync(PacketManifestSlot.Pending, ct).ConfigureAwait(false);

        if (stored is null)
            return null;

        // Shuffled before the server learned or lost a packet: a client is given ids for the
        // packets the server knows now, and the same ones the next time it asks.
        var ids = PacketIdMap.Reconcile(stored.Manifest, _timeProvider.GetUtcNow());

        if (ids.Matches(stored.Manifest))
            return stored;

        stored = stored with { Manifest = ids.ToManifest() };
        await _store.WriteAsync(PacketManifestSlot.Pending, stored, ct).ConfigureAwait(false);

        return stored;
    }

    private async Task ReloadCoreAsync(CancellationToken ct)
    {
        var stored = await _store.ReadAsync(PacketManifestSlot.Current, ct).ConfigureAwait(false);
        var ids = PacketIdMap.Reconcile(stored?.Manifest, _timeProvider.GetUtcNow());

        // Kept before it is spoken: ids drawn now and lost with this process would be drawn
        // again, differently, at the next start.
        if (stored is null || !ids.Matches(stored.Manifest))
        {
            await _store
                .WriteAsync(
                    PacketManifestSlot.Current,
                    new StoredPacketManifest(ids.ToManifest(), stored?.KeyPair),
                    ct
                )
                .ConfigureAwait(false);

            if (stored is not null)
            {
                _logger.LogWarning(
                    "The packets the server knows have changed: revision {Previous} is now {Revision}. A client built with the old manifest is disconnected at its hello",
                    stored.Manifest.Revision,
                    ids.Revision
                );
            }
        }

        var tables = new PacketTables(ids);

        Volatile.Write(ref _tables, tables);
        Volatile.Write(ref _keyPair, stored?.KeyPair);
        _loaded = true;

        _logger.LogInformation(
            "Protocol revision {Revision}: {Parsers} packets read, {Serializers} written",
            ids.Revision,
            tables.Parsers.Count,
            tables.Serializers.Count
        );
    }
}
