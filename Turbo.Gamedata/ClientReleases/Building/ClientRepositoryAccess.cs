using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Turbo.Database.Entities.ClientReleases;

namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>A repository's address and what it is read with. Not a record: one would print the token.</summary>
internal sealed class ClientRepositoryAccess(string url, string user, string? token)
{
    /// <summary>The user name GitHub wants beside a token; GitLab and Gitea take any.</summary>
    private const string USER_OF_A_TOKEN = "x-access-token";

    public string Url { get; } = url;

    public bool HasToken => token is not null;

    /// <summary>
    /// The environment that gives git the token, for this repository's host alone. In an argument
    /// or the address, every user of the machine could read it.
    /// </summary>
    public IReadOnlyDictionary<string, string> Environment =>
        token is null
            ? new Dictionary<string, string>()
            : new Dictionary<string, string>
            {
                ["GIT_CONFIG_COUNT"] = "1",
                ["GIT_CONFIG_KEY_0"] = $"http.{OriginOf(Url)}/.extraHeader",
                ["GIT_CONFIG_VALUE_0"] =
                    $"Authorization: Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes($"{(user.Length > 0 ? user : USER_OF_A_TOKEN)}:{token}"))}",
            };

    /// <summary>
    /// The address as it is saved; throws <see cref="ArgumentException"/> for one that is not a
    /// repository's web address. Git knows others (a path on this server, a program to run), and
    /// one with a password in it would be shown to everyone who sees the page.
    /// </summary>
    public static string UrlOf(string entered)
    {
        var url = entered.Trim().TrimEnd('/');

        if (url.Length == 0)
            throw new ArgumentException("Give the repository's address.");

        if (url.Length > ClientRepositoryEntity.URL_MAX_LENGTH)
            throw new ArgumentException(
                $"An address can be at most {ClientRepositoryEntity.URL_MAX_LENGTH} characters."
            );

        if (
            !Uri.TryCreate(url, UriKind.Absolute, out var address)
            || (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp)
            || address.Host.Length == 0
            || address.AbsolutePath.Trim('/').Length == 0
            || address.Query.Length > 0
            || address.Fragment.Length > 0
            || url.Any(x => char.IsControl(x) || char.IsWhiteSpace(x))
        )
            throw new ArgumentException(
                "Give the repository's web address, like https://github.com/nitrodevco/nitro-next.git. A private one is read with an access token, not an SSH key."
            );

        if (address.UserInfo.Length > 0)
            throw new ArgumentException(
                "Leave the user name and password out of the address; enter them as the access token."
            );

        return url;
    }

    /// <summary>The address's scheme, host and port: whom a token is for.</summary>
    public static string OriginOf(string url) => new Uri(url).GetLeftPart(UriPartial.Authority);
}
