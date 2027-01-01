using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Networking.Protocol;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>
/// What a build of the client says of itself (<c>client.json</c>, written by the client's
/// <c>scripts/client-release.ts</c>).
/// </summary>
/// <param name="Format">How it is made into a hotel's own; this server knows <see cref="FORMAT"/>.</param>
/// <param name="Build">The build's name.</param>
/// <param name="Hotel">The file that holds a hotel's packet ids, which the page names once.</param>
/// <param name="Incoming">Every packet the client receives, by name.</param>
/// <param name="Outgoing">Every packet it sends.</param>
internal sealed record ClientBuildRecord(
    int Format,
    string? Build,
    string? Hotel,
    IReadOnlyList<string>? Incoming,
    IReadOnlyList<string>? Outgoing
)
{
    public const int FORMAT = 1;

    /// <summary>The missing packets <see cref="ProblemWith"/> names.</summary>
    private const int NAMED = 3;

    /// <summary>
    /// Why a server with these packets can't serve the build, in words; null when it can. A packet
    /// only the server has is no problem: the client never hears of it.
    /// </summary>
    public string? ProblemWith(PacketManifest manifest)
    {
        var missing = (Incoming ?? [])
            .Where(x => !manifest.Incoming.ContainsKey(x))
            .Concat((Outgoing ?? []).Where(x => !manifest.Outgoing.ContainsKey(x)))
            .ToList();

        if (missing.Count == 0)
            return null;

        var named = string.Join(", ", missing.Take(NAMED));
        var more = missing.Count > NAMED ? $" and {missing.Count - NAMED} more" : "";

        return $"It uses packets this server doesn't have: {named}{more}. Update the server, or build a client made for it.";
    }
}
