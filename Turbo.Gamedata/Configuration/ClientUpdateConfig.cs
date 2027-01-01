using Turbo.Primitives.Settings;

namespace Turbo.Gamedata.Configuration;

/// <summary>
/// The hotel's client and how a new one reaches players (<c>Turbo:ClientUpdate</c>,
/// <c>docs/client-releases.md</c>): the builds listed, what a deploy does, the repository the server
/// builds it from, the token a build reaches the hotel with, and the hook that has a client built
/// somewhere else.
/// </summary>
public sealed class ClientUpdateConfig
{
    public const string SECTION_NAME = "Turbo:ClientUpdate";

    /// <summary>
    /// The folder the live client's files are kept in, and the code it is built from. A relative
    /// path is under the server's own folder.
    /// </summary>
    public string Directory { get; init; } = "client-releases";

    /// <summary>The largest client a build may send, in megabytes.</summary>
    public int UploadMaxMegabytes { get; init; } = 128;

    /// <summary>
    /// How many of the last published clients are listed under Client → Releases. Only the live
    /// one's files are kept; an earlier one is built from its commit again.
    /// </summary>
    [LiveSetting]
    public int KeepReleases { get; init; } = 5;

    /// <summary>
    /// How many days a target keeps the files its client no longer uses. A page that was open since
    /// before a deploy still loads parts of its own build.
    /// </summary>
    [LiveSetting]
    public int KeepOldFilesDays { get; init; } = 7;

    /// <summary>
    /// Whether every release goes live with new packet ids and, while clients encrypt, a new key.
    /// The panel's deploy offers it as its default; a release deployed on arrival follows it.
    /// </summary>
    [LiveSetting]
    public bool ShuffleOnRelease { get; init; }

    /// <summary>
    /// Whether a release a build sends with the build token goes live by itself. Off, it waits for
    /// staff. On, whoever has the token decides what players run.
    /// </summary>
    [LiveSetting]
    public bool DeployOnArrival { get; init; }

    /// <summary>
    /// Whether a push to the branch chosen under Client → Releases is built and deployed by itself,
    /// shuffled when <see cref="ShuffleOnRelease"/> is on. On, whoever can push to that branch
    /// decides what players run, and runs code on this server. Building a chosen commit turns it off.
    /// </summary>
    [LiveSetting]
    public bool DeployOnPush { get; init; }

    /// <summary>How often the client's repository is asked for a push, in seconds; 0 never asks.</summary>
    [LiveSetting]
    public int RepositoryCheckSeconds { get; init; } = 60;

    /// <summary>How long fetching the client's code may take, and building it, in minutes.</summary>
    [LiveSetting]
    public int BuildMinutes { get; init; } = 20;

    /// <summary>
    /// The base64 AES-256 key sealing the repository's access token. Empty: one is made once and
    /// kept in <see cref="Directory"/> as <c>.repository-key</c>.
    /// </summary>
    [SecretSetting]
    public string SecretKey { get; init; } = "";

    /// <summary>
    /// How long the server goes on asking a target's public address for what it published there,
    /// in seconds, before it puts the client before back.
    /// </summary>
    [LiveSetting]
    public int PageCheckSeconds { get; init; } = 20;

    /// <summary>
    /// The build hook: the web address the server calls to have a client hosted somewhere else
    /// built with the waiting ids and published. It is called from the server, never from a
    /// browser. Empty: the hotel has none.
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

    /// <summary>How long a deploy waits for the build the hook started to say it is published, in minutes.</summary>
    [LiveSetting]
    public int DeployReportMinutes { get; init; } = 30;

    /// <summary>
    /// The token a client build sends (<c>Authorization: Bearer</c>) to read the packet manifest,
    /// to say it is published and to send a release. It opens those routes and nothing else. Empty:
    /// they refuse every caller.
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

    /// <summary>Requests one address may make to the build token's routes a minute.</summary>
    public int BuildRequestsPerMinute { get; init; } = 30;

    /// <summary>Lines of a job's log kept for the panel; older ones are let go.</summary>
    public int JobLogLimit { get; init; } = 200;
}
