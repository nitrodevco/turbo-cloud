using System.Collections.Immutable;
using Turbo.Assets.Asar;

namespace Turbo.Habbo.Client;

/// <summary>
/// A downloaded release of Habbo's HTML client, opened: its version, the environment followed, the
/// archive, the client's folder in it, and each file's SHA-256 as its manifest lists it.
/// </summary>
public sealed record HabboClientRelease(
    string Version,
    string Environment,
    AsarArchive Asar,
    string ClientRoot,
    ImmutableDictionary<string, string> FileHashes
)
{
    /// <summary>A file of the client (a path as its manifest lists it); null when it has none.</summary>
    public byte[]? Read(string path) => Asar.Read(ClientRoot + path);
}
