using Turbo.Primitives.Networking.Enums;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Protocol;

namespace Turbo.Tests.Support;

/// <summary>
/// A hotel's stored packet manifests without a database: what a test put in a slot, or what the
/// protocol last wrote there. <see cref="Writes"/> counts the protocol's writes.
/// </summary>
internal sealed class MemoryPacketManifestStore : IPacketManifestStore
{
    public Dictionary<PacketManifestSlot, PacketManifest> Slots { get; } = [];

    /// <summary>The key pair kept with a slot's manifest, for one that has one.</summary>
    public Dictionary<PacketManifestSlot, string> KeyPairs { get; } = [];

    public int Writes { get; private set; }

    public Task<StoredPacketManifest?> ReadAsync(PacketManifestSlot slot, CancellationToken ct) =>
        Task.FromResult(
            Slots.TryGetValue(slot, out var manifest)
                ? new StoredPacketManifest(manifest, KeyPairs.GetValueOrDefault(slot))
                : null
        );

    public Task WriteAsync(
        PacketManifestSlot slot,
        StoredPacketManifest manifest,
        CancellationToken ct
    )
    {
        Keep(slot, manifest.Manifest, manifest.KeyPair);
        Writes++;

        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(PacketManifestSlot slot, CancellationToken ct)
    {
        KeyPairs.Remove(slot);

        return Task.FromResult(Slots.Remove(slot));
    }

    public Task<bool> PromotePendingAsync(CancellationToken ct)
    {
        if (!Slots.Remove(PacketManifestSlot.Pending, out var pending))
            return Task.FromResult(false);

        KeyPairs.Remove(PacketManifestSlot.Pending, out var keyPair);
        Keep(PacketManifestSlot.Current, pending, keyPair);

        return Task.FromResult(true);
    }

    private void Keep(PacketManifestSlot slot, PacketManifest manifest, string? keyPair)
    {
        Slots[slot] = manifest;

        if (keyPair is null)
            KeyPairs.Remove(slot);
        else
            KeyPairs[slot] = keyPair;
    }
}
