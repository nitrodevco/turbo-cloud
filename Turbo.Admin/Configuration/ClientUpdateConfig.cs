using Turbo.Primitives.Settings;

namespace Turbo.Admin.Configuration;

/// <summary>
/// Bringing a client built with new packet ids into use (<c>Turbo:ClientUpdate</c>,
/// <c>docs/packet-ids.md</c>): where the panel asks for a client build, the token that build
/// reads the manifest and reports back with, and how long players are warned before the server
/// starts speaking the new ids.
/// </summary>
public sealed class ClientUpdateConfig
{
    public const string SECTION_NAME = "Turbo:ClientUpdate";

    /// <summary>
    /// The web address the server calls to have the client built and published again: a deploy
    /// hook of the host the client is on. It is called from the server, never from a browser.
    /// Empty: the panel offers no deploy, and the client is built by hand.
    /// </summary>
    [LiveSetting]
    [SecretSetting]
    public string DeployUrl { get; init; } = "";

    /// <summary>The HTTP method <see cref="DeployUrl"/> is called with.</summary>
    [LiveSetting]
    public string DeployMethod { get; init; } = "GET";

    /// <summary>How long the call to <see cref="DeployUrl"/> may take, in seconds.</summary>
    [LiveSetting]
    public int DeployTimeoutSeconds { get; init; } = 30;

    /// <summary>
    /// The token a client build sends (<c>Authorization: Bearer</c>) to read the packet manifest
    /// and to say it has finished. It opens those two routes and nothing else. Empty: both
    /// refuse every caller.
    /// </summary>
    [LiveSetting]
    [SecretSetting]
    public string BuildToken { get; init; } = "";

    /// <summary>
    /// How many seconds everyone online is warned for before the server speaks the new ids and
    /// closes every connection, for clients to load the new build. 0: at once.
    /// </summary>
    [LiveSetting]
    public int ReloadNoticeSeconds { get; init; } = 30;

    /// <summary>Manifest and finished-build requests one address may make a minute.</summary>
    public int BuildRequestsPerMinute { get; init; } = 30;
}
