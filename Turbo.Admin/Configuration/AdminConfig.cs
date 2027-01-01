using Turbo.Primitives.Settings;

namespace Turbo.Admin.Configuration;

/// <summary>
/// The admin panel's API (<c>Turbo:Admin</c>), served on the hotel's web host
/// (<c>Turbo:WebApi</c>) under <c>/api/admin</c>. Off unless enabled: it is a way into the
/// hotel, so a hotel turns it on knowingly, and puts it behind a TLS proxy the way the game
/// socket is.
/// </summary>
public sealed class AdminConfig
{
    public const string SECTION_NAME = "Turbo:Admin";

    [StartupSetting]
    public bool Enabled { get; init; }

    /// <summary>
    /// Where the panel is served. Setup links point here, passkeys are bound to its domain, and
    /// it is the one origin the API accepts browser requests from.
    /// </summary>
    [StartupSetting]
    public string PanelUrl { get; init; } = "http://localhost:5173";

    /// <summary>How long a setup link (<c>adminsetup</c>) works. It also works only once.</summary>
    public int SetupLinkHours { get; init; } = 24;

    /// <summary>
    /// The address of a setup link: the panel's setup page, with the token in the fragment, which
    /// browsers never send to a server, so it stays out of access logs and referrers.
    /// </summary>
    public string SetupLinkUrl(string token) => $"{PanelUrl.TrimEnd('/')}/setup#token={token}";

    /// <summary>How long a browser has to answer a passkey prompt.</summary>
    public int CeremonyMinutes { get; init; } = 5;

    /// <summary>How long a panel session lasts before signing in again.</summary>
    public int SessionHours { get; init; } = 12;

    /// <summary>Sessions one player may hold at once; signing in past it ends their oldest.</summary>
    public int MaxSessionsPerPlayer { get; init; } = 5;

    /// <summary>Sign-in and setup requests one address may make a minute.</summary>
    public int SignInAttemptsPerMinute { get; init; } = 10;

    /// <summary>
    /// The domain passkeys are bound to. Empty means the panel's own host (from
    /// <see cref="PanelUrl"/>). A parent domain (<c>example.com</c>) lets them work on every
    /// subdomain, but then any of those sites can ask for them.
    /// </summary>
    [StartupSetting]
    public string PasskeyRpId { get; init; } = "";

    /// <summary>The longest command line the console accepts.</summary>
    public int MaxCommandLength { get; init; } = 1000;

    /// <summary>Rooms per page in the panel's room search.</summary>
    public int RoomSearchPageSize { get; init; } = 25;

    /// <summary>Room models per page on the panel's Room models page.</summary>
    public int RoomModelsPageSize { get; init; } = 50;

    /// <summary>The most room models one imported file may hold.</summary>
    public int RoomModelsImportMax { get; init; } = 500;

    /// <summary>The longest text the room search accepts.</summary>
    public int RoomSearchMaxLength { get; init; } = 64;

    /// <summary>Players per page in the panel's player search.</summary>
    public int PlayerSearchPageSize { get; init; } = 25;

    /// <summary>Entries per page in the panel's command log.</summary>
    public int CommandLogPageSize { get; init; } = 50;

    /// <summary>How often the Performance page's figures are taken, in seconds.</summary>
    public int PerformanceSampleSeconds { get; init; } = 10;

    /// <summary>How many hours of figures the Performance page keeps, in memory.</summary>
    public int PerformanceHistoryHours { get; init; } = 24;

    /// <summary>The most points a Performance chart is sent; longer ranges are merged into this many.</summary>
    public int PerformanceMaxPoints { get; init; } = 360;

    /// <summary>Lines per page in the panel's chat log, and on each side of a line in context.</summary>
    public int ChatlogPageSize { get; init; } = 100;

    /// <summary>Visits per page in the panel's room visits log.</summary>
    public int RoomVisitsPageSize { get; init; } = 100;

    /// <summary>Bans and cautions per page in the panel's sanctions log.</summary>
    public int SanctionsPageSize { get; init; } = 50;

    /// <summary>Changes per page in the panel's currency log.</summary>
    public int CurrencyLogPageSize { get; init; } = 100;

    /// <summary>Messages per page in the panel's private messages log.</summary>
    public int MessagesPageSize { get; init; } = 100;

    /// <summary>Calls for help per page on the panel's Reports page.</summary>
    public int ReportsPageSize { get; init; } = 50;

    /// <summary>
    /// How long a request for long work (a catalog reset, an import) waits for it before it
    /// answers that the work goes on and the panel asks after it; kept well under the panel's
    /// proxy's timeout.
    /// </summary>
    public int JobWaitSeconds { get; init; } = 3;

    /// <summary>How long a finished job's answer is kept for the one who started it to collect.</summary>
    public int JobKeepMinutes { get; init; } = 30;

    /// <summary>
    /// Where a database backup built in the panel is written before it is downloaded. Empty is a
    /// <c>turbo-backups</c> folder in the system's temporary folder; a relative path is under the
    /// server's own folder. Point it at a disk with room for the tables backed up.
    /// </summary>
    public string DatabaseBackupDirectory { get; init; } = "";

    /// <summary>How long a database backup built in the panel is kept to download, then deleted.</summary>
    public int DatabaseBackupKeepMinutes { get; init; } = 60;

    /// <summary>
    /// The largest file the catalog editor restores the catalog from: a backup's downloaded
    /// file, JSON, gzipped or not.
    /// </summary>
    public int CatalogRestoreMaxMegabytes { get; init; } = 100;

    /// <summary>
    /// The page layouts the catalog editor offers, besides any a page already uses: those the
    /// client ships a window for, and the codes it maps onto one (<c>bots</c> is drawn as
    /// <c>default_3x3</c>). A code the client has no window for leaves the page empty.
    /// </summary>
    public string[] CatalogLayouts { get; init; } =
    [
        "badge_display",
        "bots",
        "builders_club_addons",
        "builders_club_frontpage",
        "builders_club_loyalty",
        "club_buy",
        "club_gifts",
        "default_3x3",
        "default_3x3_color_grouping",
        "default_3x3_extrainfo",
        "frontpage4",
        "frontpage_featured",
        "guild_custom_furni",
        "guild_forum",
        "guild_frontpage",
        "info_duckets",
        "info_loyalty",
        "info_rentables",
        "loyalty_vip_buy",
        "marketplace",
        "marketplace_own_items",
        "monkey",
        "niko",
        "petcustomization",
        "pets",
        "pets2",
        "pets3",
        "pixeleffects",
        "recolorable_furniture",
        "recycler",
        "recycler_info",
        "recycler_prizes",
        "roomads",
        "single_bundle",
        "sold_ltd_items",
        "soundmachine",
        "spaces_new",
        "trophies",
        "vip_buy",
    ];

    /// <summary>
    /// The client's login address with <c>{ticket}</c> where a login ticket goes, such as
    /// <c>https://hotel.example.com/client?sso={ticket}</c>, so the panel can hand out a link to
    /// log in with. Empty shows the ticket alone. It is also the page an image address in the
    /// external variables that names no host is under, as the client reads it.
    /// </summary>
    [LiveSetting]
    [UrlSetting]
    public string ClientLoginUrl { get; init; } = "";

    /// <summary>
    /// The client page the panel draws its previews in, the game's own windows (the client's
    /// <c>?preview</c> host), such as <c>https://hotel.example.com/client</c>. Empty means the page of
    /// <see cref="ClientLoginUrl"/>. The client only takes a preview from an origin its
    /// <c>preview.allowed_origins</c> external variable names: the panel's.
    /// </summary>
    [LiveSetting]
    [UrlSetting]
    public string ClientPreviewUrl { get; init; } = "";

    /// <summary>
    /// The avatar imager the panel draws avatars, heads and badges with (nitro-imager, or any
    /// server answering Habbo's <c>/avatar?figure=...&amp;headonly=1</c>), as its address:
    /// <c>https://imager.example.com</c>. It must send CORS headers for previews drawn on a
    /// canvas. Empty, previews show no avatars.
    /// </summary>
    [LiveSetting]
    [UrlSetting]
    public string ImagerUrl { get; init; } = "";

    /// <summary>The hits the panel's search lists of each kind; the rest are on that kind's page.</summary>
    public int SearchHitsPerKind { get; init; } = 5;

    /// <summary>How far back the panel's bell looks, in days.</summary>
    public int NotificationDays { get; init; } = 7;

    /// <summary>The most of each kind the panel's bell lists.</summary>
    public int NotificationsPerKind { get; init; } = 20;

    /// <summary>The longest a login ticket from the panel can work for, in days, short of never.</summary>
    public int TicketMaxLifetimeDays { get; init; } = 365;

    /// <summary>Furniture the catalog editor's item picker lists at once.</summary>
    public int CatalogFurnitureSearchLimit { get; init; } = 25;

    /// <summary>Items a catalog page builder's preview lists at once; applying is not limited by it.</summary>
    public int CatalogBuilderItemLimit { get; init; } = 500;

    /// <summary>The longest room alert the panel sends, as <c>:roomalert</c>'s limit is in the hotel.</summary>
    public int RoomAlertMaxLength { get; init; } = 500;

    /// <summary>The longest a player can be muted in a room from the panel, in minutes.</summary>
    public int RoomMuteMaxMinutes { get; init; } = 60;

    /// <summary>
    /// How long the live feed gathers changes before sending them, so a busy hotel sends the
    /// panel one message a beat rather than one per player who walks into a room.
    /// </summary>
    public int LiveBatchMs { get; init; } = 1000;

    /// <summary>
    /// How often a quiet live stream sends a keep-alive, and checks the session behind it is still
    /// signed in and allowed the panel. Under the 100 seconds Cloudflare lets a quiet response sit.
    /// </summary>
    public int LiveHeartbeatSeconds { get; init; } = 25;

    /// <summary>The largest body a plugin's admin endpoint is sent, in bytes; a larger one is refused.</summary>
    public int PluginMaxBodyBytes { get; init; } = 1024 * 1024;

    /// <summary>How long a plugin's admin endpoint has to answer, in seconds, before the panel is told it timed out.</summary>
    public int PluginTimeoutSeconds { get; init; } = 30;
}
