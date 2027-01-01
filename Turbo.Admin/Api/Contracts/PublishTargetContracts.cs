using System;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// A publish target as staff enter it, for the assets or for the client (<c>PublishTargetInput</c>). <c>password</c> null keeps the
/// saved one, and empty removes it; <c>cloudflareToken</c> likewise. An empty
/// <c>cloudflareZoneId</c> purges nothing after a publish.
/// </summary>
public sealed record PublishTargetInput(
    string? Name,
    string? Protocol,
    string? Host,
    int Port,
    string? User,
    string? Password,
    string? RemotePath,
    string? PublicUrl,
    bool AllowSelfSigned,
    string? CloudflareZoneId = null,
    string? CloudflareToken = null
)
{
    /// <summary>The edit this asks for; null when its protocol isn't one.</summary>
    public PublishTargetEdit? ToEdit() =>
        PublishProtocols.TryParse(Protocol, out var protocol)
            ? new PublishTargetEdit
            {
                Name = Name ?? "",
                Protocol = protocol,
                Host = Host ?? "",
                Port = Port,
                User = User ?? "",
                Password = Password,
                RemotePath = RemotePath ?? "",
                PublicUrl = PublicUrl ?? "",
                AllowSelfSigned = AllowSelfSigned,
                CloudflareZoneId = CloudflareZoneId ?? "",
                CloudflareToken = CloudflareToken,
            }
            : null;
}

/// <summary>Whether a target could be reached and its folder listed, and what happened.</summary>
public sealed record PublishTestResponse(bool Ok, string Message);

/// <summary>Protocols by the names the panel uses: <c>folder</c>, <c>ftp</c>, <c>ftps</c>, <c>sftp</c>.</summary>
public static class PublishProtocols
{
    public static string NameOf(PublishProtocol protocol) => protocol.ToString().ToLowerInvariant();

    /// <summary>The protocol by its name; false for a name that isn't one (a number included).</summary>
    public static bool TryParse(string? name, out PublishProtocol protocol)
    {
        foreach (var known in Enum.GetValues<PublishProtocol>())
        {
            if (string.Equals(NameOf(known), name?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                protocol = known;

                return true;
            }
        }

        protocol = default;

        return false;
    }
}
