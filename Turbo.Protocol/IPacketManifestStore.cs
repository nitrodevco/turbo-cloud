using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Networking.Enums;
using Turbo.Primitives.Networking.Protocol;

namespace Turbo.Protocol;

/// <summary>Where the hotel keeps its packet manifests between starts.</summary>
internal interface IPacketManifestStore
{
    /// <summary>The manifest kept in <paramref name="slot"/>, or null when there is none.</summary>
    public Task<PacketManifest?> ReadAsync(PacketManifestSlot slot, CancellationToken ct);

    /// <summary>Keeps <paramref name="manifest"/> in <paramref name="slot"/>, in place of what was there.</summary>
    public Task WriteAsync(PacketManifestSlot slot, PacketManifest manifest, CancellationToken ct);
}
