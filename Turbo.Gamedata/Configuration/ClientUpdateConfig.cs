using Turbo.Primitives.Settings;

namespace Turbo.Gamedata.Configuration;

/// <summary>
/// The hotel's client and how a new one reaches players (<c>Turbo:ClientUpdate</c>,
/// <c>docs/client-releases.md</c>): what a deploy does, and how the server builds it from its
/// repository.
/// </summary>
public sealed class ClientUpdateConfig
{
    public const string SECTION_NAME = "Turbo:ClientUpdate";

    /// <summary>
    /// The folder the live client's files are kept in, the code it is built from and its imagers. A
    /// relative path is under the server's own folder.
    /// </summary>
    [StartupSetting]
    public string Directory { get; init; } = "client-releases";

    /// <summary>
    /// How many days a target keeps the files its client no longer uses. A page that was open since
    /// before a deploy still loads parts of its own build.
    /// </summary>
    [LiveSetting]
    public int KeepOldFilesDays { get; init; } = 7;

    /// <summary>
    /// Whether every client that is deployed goes live with new packet ids and, while clients
    /// encrypt, a new key. Everyone online is warned and disconnected for a moment then. Off, it
    /// goes live with the ones spoken now, and nobody notices.
    /// </summary>
    [LiveSetting]
    public bool ShuffleOnRelease { get; init; } = true;

    /// <summary>
    /// Whether a push to the branch chosen on the panel's Client page is built and deployed by itself.
    /// On, whoever can push to that branch decides what players run, and runs code on this server.
    /// Building a chosen commit turns it off.
    /// </summary>
    [LiveSetting]
    public bool DeployOnPush { get; init; }

    /// <summary>
    /// Whether the imager runs, which draws avatars, badges, pets and furniture. It is always that of
    /// the live client's commit: built with each client, and when this is turned on. The service on
    /// this server runs it (<c>scripts/imager/serve.mjs</c>).
    /// </summary>
    [LiveSetting]
    public bool RunImager { get; init; }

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
    /// How many seconds everyone online is warned for before the server speaks the new ids and
    /// closes every connection, for clients to load the new build. 0: at once.
    /// </summary>
    [LiveSetting]
    public int ReloadNoticeSeconds { get; init; } = 30;

    /// <summary>Lines of a job's log kept for the panel; older ones are let go.</summary>
    public int JobLogLimit { get; init; } = 200;
}
