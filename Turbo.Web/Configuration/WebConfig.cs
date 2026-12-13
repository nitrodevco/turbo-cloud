using Turbo.Primitives.Settings;

namespace Turbo.Web.Configuration;

/// <summary>
/// The public API (<c>Turbo:Web</c>): the site it answers, Discord sign-in, new accounts, and
/// the client it opens. Off unless enabled. Its routes are served on the hotel's web host
/// (<c>Turbo:WebApi</c>) under <c>/api/public</c>; the public domain's proxy passes that prefix
/// and not <c>/api/admin</c>, so it reaches nothing of the panel.
/// </summary>
public sealed class WebConfig
{
    public const string SECTION_NAME = "Turbo:Web";

    public bool Enabled { get; init; }

    /// <summary>
    /// The public site's address. Discord sends people back to its
    /// <c>/api/public/auth/discord/callback</c>, and sign-ins end on its pages. Cookies are marked
    /// secure when it is https.
    /// </summary>
    [UrlSetting]
    public string SiteUrl { get; init; } = "http://localhost:5175";

    /// <summary>The hotel's name, shown on the site.</summary>
    public string HotelName { get; init; } = "Turbo";

    /// <summary>
    /// The client's address with <c>{ticket}</c> where the login ticket goes, such as
    /// <c>https://play.example.com/?sso={ticket}</c>. The site loads it in a frame, so the
    /// client's host must allow being framed by the site.
    /// </summary>
    [UrlSetting]
    public string ClientUrl { get; init; } = "";

    /// <summary>
    /// A picture of a player's look, with <c>{figure}</c> for their figure string, such as a
    /// habbo-imaging address. Empty shows their initials.
    /// </summary>
    public string AvatarImageUrl { get; init; } = "";

    /// <summary>Whether a Discord account with no player yet may make one. Sign-ins work either way.</summary>
    public bool RegistrationOpen { get; init; } = true;

    /// <summary>How long a sign-in to the site lasts.</summary>
    public int SessionDays { get; init; } = 30;

    /// <summary>How long the ticket Play hands the client works; it is used up by its login anyway.</summary>
    public int PlayTicketMinutes { get; init; } = 5;

    /// <summary>How long someone has to pick their name after signing in with Discord the first time.</summary>
    public int SignUpMinutes { get; init; } = 15;

    /// <summary>Sign-in and sign-up requests one address may make a minute.</summary>
    public int SignInAttemptsPerMinute { get; init; } = 20;

    /// <summary>
    /// Whether <c>/api/public/version</c> names the server's version and the commit it was built from, so
    /// a deploy can be checked from outside. Off, the endpoint is not there.
    /// </summary>
    public bool ShowVersion { get; init; } = true;

    public DiscordConfig Discord { get; init; } = new();

    public WiredApiConfig WiredApi { get; init; } = new();

    public PublicApiConfig PublicApi { get; init; } = new();

    public PluginRoutesConfig PluginRoutes { get; init; } = new();
}
