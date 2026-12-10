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

    public int Writes { get; private set; }

    public Task<PacketManifest?> ReadAsync(PacketManifestSlot slot, CancellationToken ct) =>
        Task.FromResult(Slots.GetValueOrDefault(slot));

    public Task WriteAsync(PacketManifestSlot slot, PacketManifest manifest, CancellationToken ct)
    {
        Slots[slot] = manifest;
        Writes++;

        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(PacketManifestSlot slot, CancellationToken ct) =>
        Task.FromResult(Slots.Remove(slot));

    public Task<bool> PromotePendingAsync(CancellationToken ct)
    {
        if (!Slots.Remove(PacketManifestSlot.Pending, out var pending))
            return Task.FromResult(false);

        Slots[PacketManifestSlot.Current] = pending;

        return Task.FromResult(true);
    }
}
