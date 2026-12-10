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

    /// <summary>
    /// Reads the hotel's stored manifest and speaks its headers, giving one to each packet the
    /// manifest lacks and storing the result when it differs.
    /// </summary>
    public Task ReloadAsync(CancellationToken ct);
}
