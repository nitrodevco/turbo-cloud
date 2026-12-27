using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Networking.Enums;

namespace Turbo.Protocol;

/// <summary>Where the hotel keeps its packet manifests between starts.</summary>
internal interface IPacketManifestStore
{
    /// <summary>The manifest kept in <paramref name="slot"/>, or null when there is none.</summary>
    public Task<StoredPacketManifest?> ReadAsync(PacketManifestSlot slot, CancellationToken ct);

    /// <summary>Keeps <paramref name="manifest"/> in <paramref name="slot"/>, in place of what was there.</summary>
    public Task WriteAsync(
        PacketManifestSlot slot,
        StoredPacketManifest manifest,
        CancellationToken ct
    );

    /// <summary>Empties <paramref name="slot"/>. False when nothing was kept there.</summary>
    public Task<bool> DeleteAsync(PacketManifestSlot slot, CancellationToken ct);

    /// <summary>
    /// Makes the pending manifest and its key pair the current ones and empties the pending slot, as
    /// one change.
    /// False when nothing was pending.
    /// </summary>
    public Task<bool> PromotePendingAsync(CancellationToken ct);
}
