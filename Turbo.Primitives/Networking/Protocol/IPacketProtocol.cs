using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Packets;

namespace Turbo.Primitives.Networking.Protocol;

/// <summary>
/// The one protocol the server speaks: which header is which message, and how each is read and
/// written. Every session is served by it; a client whose hello names another
/// <see cref="Revision"/> is disconnected. The headers are the hotel's own
/// (<see cref="PacketManifest"/>), so read these members for each packet and keep none of them:
/// <see cref="ReloadAsync"/> replaces them all.
/// </summary>
public interface IPacketProtocol
{
    /// <summary>What a client's hello must name as its production to be served.</summary>
    public string Revision { get; }

    public IDictionary<int, IParser> Parsers { get; }

    public IDictionary<Type, ISerializer> Serializers { get; }

    /// <summary>
    /// The serializers that stand in for one of <see cref="Serializers"/> for a session whose
    /// client named a protocol feature in its hello (<see cref="Features.ClientFeatures"/>):
    /// feature name, then composer type. A composer type two of a session's features both
    /// claim is written by the feature whose name sorts first (ordinal).
    /// </summary>
    public IReadOnlyDictionary<
        string,
        IReadOnlyDictionary<Type, ISerializer>
    > FeatureSerializers { get; }

    /// <summary>The ids the server speaks now, as a client reads them.</summary>
    public PacketManifest Manifest { get; }

    /// <summary>
    /// The rotated ids waiting for a client built with them (<see cref="RotateAsync"/>), for the
    /// packets the server knows now; null when none wait.
    /// </summary>
    public Task<PacketManifest?> ReadPendingAsync(CancellationToken ct);

    /// <summary>
    /// Draws every packet but the pinned ones a new random header and stores the result as the
    /// pending manifest, in place of one already waiting. The server goes on speaking its
    /// current ids until <see cref="ActivatePendingAsync"/>.
    /// </summary>
    public Task<PacketManifest> RotateAsync(CancellationToken ct);

    /// <summary>Forgets the pending manifest. False when none waited.</summary>
    public Task<bool> DiscardPendingAsync(CancellationToken ct);

    /// <summary>
    /// Makes the pending manifest the hotel's own and speaks it from then on, for every session:
    /// a client built with the ids before it no longer understands the server, so the caller
    /// closes those sessions. False when none waited.
    /// </summary>
    public Task<bool> ActivatePendingAsync(CancellationToken ct);

    /// <summary>
    /// Reads the hotel's stored manifest and speaks its headers, giving one to each packet the
    /// manifest lacks and storing the result when it differs.
    /// </summary>
    public Task ReloadAsync(CancellationToken ct);
}
