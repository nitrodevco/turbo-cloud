using System.Collections.Generic;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// The client's external variables that say where the rest of the hotel is, besides its files
/// (<see cref="ClientBundleVariables"/>, <see cref="ClientImageVariables"/>).
/// </summary>
public static class ClientAddressVariables
{
    /// <summary>The game connection, a <c>ws</c> or <c>wss</c> address.</summary>
    public const string SOCKET = "socket.url";

    /// <summary>A group's badge from the imager, with <c>%badgedata%</c> for its code.</summary>
    public const string GROUP_BADGE = "badge.asset.group.url";

    /// <summary>The same where Flash's windows ask for it, with <c>%imagerdata%</c>.</summary>
    public const string GROUP_BADGE_IMAGE = "group.badge.url";

    /// <summary>
    /// The addresses, as a list, that may draw previews in the client's page (nitro-react
    /// <c>previewHost.ts</c>): the admin panel's.
    /// </summary>
    public const string PREVIEW_ORIGINS = "preview.allowed_origins";

    private static readonly JsonSerializerOptions WRITING = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The variables that have the client load groups' badges from the imager at an address, as JSON.</summary>
    public static IReadOnlyDictionary<string, string> GroupBadgesFrom(string imager)
    {
        var badges = $"{imager.TrimEnd('/')}/badge/";

        return new Dictionary<string, string>
        {
            [GROUP_BADGE] = JsonSerializer.Serialize($"{badges}%badgedata%.gif", WRITING),
            [GROUP_BADGE_IMAGE] = JsonSerializer.Serialize($"{badges}%imagerdata%.gif", WRITING),
        };
    }
}
