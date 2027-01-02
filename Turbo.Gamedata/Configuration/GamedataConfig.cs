using Turbo.Habbo;
using Turbo.Primitives.Settings;

namespace Turbo.Gamedata.Configuration;

/// <summary>
/// The hotel's gamedata (<c>Turbo:Gamedata</c>): where Habbo's updates come from, and the
/// routes under <c>/gamedata</c> that serve the files the client loads, on the hotel's web host
/// (<c>Turbo:WebApi</c>). The files are built and Habbo is checked whether or not they are
/// served; serving them is off unless enabled, as every way into the hotel is.
/// </summary>
public sealed class GamedataConfig
{
    public const string SECTION_NAME = "Turbo:Gamedata";

    /// <summary>Whether the gamedata files are served.</summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// Where clients find the gamedata, used as it is: the address a reverse proxy passes on to
    /// <c>/gamedata</c> on the web host, whether it ends in that
    /// (<c>https://example.com/gamedata</c>) or not (<c>https://gamedata.example.com</c>). Every
    /// address the client is given starts with it. Empty takes the address a request came to.
    /// </summary>
    [UrlSetting]
    public string PublicUrl { get; init; } = "";

    /// <summary>The Habbo hotel updates are taken from: <c>com</c>, <c>nl</c>, <c>com.br</c>, ...</summary>
    public string HabboDomain { get; init; } = "com";

    /// <summary>
    /// Where Habbo's gamedata files are asked for: <c>{domain}</c> and <c>{file}</c>
    /// (<c>external_variables</c>, <c>furnidata_json</c>, ...) are filled in. The address
    /// redirects to the file's current hash. Habbo's list of those hashes is asked for with
    /// <c>hashes</c> as the file and no <c>/0</c> (<c>/gamedata/hashes</c>).
    /// </summary>
    [UrlSetting]
    public string HabboGamedataUrl { get; init; } = HabboUrls.GAMEDATA;

    /// <summary>
    /// Habbo's external variables the hotel never takes in from Habbo updates, besides those that
    /// follow a setting or a file, those the hotel keeps itself and the reception's: keys, where
    /// <c>*</c> stands for any characters (<c>socket.*</c>, <c>*.url</c>), in any case. By default
    /// the hotel's connection, hosts and addresses.
    /// </summary>
    [LiveSetting]
    public string[] HabboVariableIgnore { get; init; } =
    [
        "socket.*",
        "connection.info.*",
        "url.prefix",
        "url.prefix.*",
        "*url*",
        "*.uri",
        "*.host",
        "*.host.*",
        "*.domain",
        "*.port",
        "*.port.*",
        "*.path",
        "external.*.txt",
        "pocket.api.*",
    ];

    /// <summary>
    /// Habbo's external variables whose value is a web address (<c>https://...</c>, <c>//...</c>)
    /// are not taken in from Habbo updates either: they point at Habbo's hosts.
    /// </summary>
    [LiveSetting]
    public bool HabboVariableSkipAddresses { get; init; } = true;

    /// <summary>How often Habbo is asked for a new release, in minutes. Zero checks only when staff ask.</summary>
    public int ReleaseCheckMinutes { get; init; } = 30;

    /// <summary>
    /// Versions of each of Habbo's files (furniture data, texts, product data, figure data,
    /// external variables) kept, newest first; at least one. Only the newest is read: the one
    /// before it is for staff reviewing it as a check finds another.
    /// </summary>
    public int KeepHabboVersions { get; init; } = 2;

    /// <summary>
    /// Whether a hotel that never took in Habbo's furniture, texts, product data or figure data
    /// takes in the first it finds by itself, and publishes the artwork once to each asset host.
    /// Updates after that wait for staff either way.
    /// </summary>
    public bool FillNewHotel { get; init; }

    /// <summary>How long a request to Habbo may take, in seconds. Its furniture data is a large file.</summary>
    public int HabboTimeoutSeconds { get; init; } = 120;

    /// <summary>
    /// Which of Habbo's environments' HTML client the hotel's client libraries are built from:
    /// <c>production</c>, <c>sandbox</c>, or <c>auto</c> - the first of those with a release
    /// downloaded. The sandbox gets releases first. Read as each build starts, so a change applies
    /// to the next one.
    /// </summary>
    [LiveSetting]
    public string ClientEnvironment { get; init; } = "auto";

    /// <summary>Releases of Habbo's HTML client kept, newest first, besides any an environment is on.</summary>
    public int ClientKeepReleases { get; init; } = 5;

    /// <summary>
    /// What a release of Habbo's HTML client with a new chat library does to the chat styles:
    /// <c>follow</c> takes its styles and updates each the hotel has not changed since it took it,
    /// <c>replace</c> replaces the hotel's changes too, <c>off</c> takes nothing (the chat styles tab
    /// still can).
    /// </summary>
    public string ClientChatStyles { get; init; } = "follow";

    /// <summary>
    /// A release of Habbo's HTML client the hotel follows is built from as soon as it is downloaded,
    /// once no other asset job runs - what changed in it. Off, it is built at the next asset sync, or
    /// with Build now.
    /// </summary>
    public bool ClientBuildAfterDownload { get; init; } = true;

    /// <summary>How long downloading a release of Habbo's HTML client may take, in minutes (it is 20-150 MB).</summary>
    public int ClientDownloadMinutes { get; init; } = 30;

    /// <summary>
    /// Where a furniture's asset file is, read when an update is taken in for its states and the
    /// rest the file says: <c>{domain}</c>, <c>{revision}</c> and <c>{name}</c> (the classname
    /// without its <c>*N</c> colour) are filled in.
    /// </summary>
    [UrlSetting]
    public string FurnitureFileUrl { get; init; } = HabboUrls.FURNITURE_FILE;

    /// <summary>Furniture files downloaded at once while an update is taken in.</summary>
    public int FurnitureFileConcurrency { get; init; } = 8;

    /// <summary>Builds of each file kept besides the current one, for clients still holding their address.</summary>
    public int KeepBuilds { get; init; } = 10;

    /// <summary>
    /// How often a file's rows are checked in the database, in seconds: how soon an edit made on
    /// another silo reaches this one's files. An edit made on this silo reaches them at once.
    /// </summary>
    public int FileCheckSeconds { get; init; } = 5;

    /// <summary>Items an import preview lists; the counts cover every item.</summary>
    public int PreviewItemLimit { get; init; } = 500;

    /// <summary>Texts per page of a search.</summary>
    public int TextPageSize { get; init; } = 50;

    /// <summary>Furniture definitions per page of the panel's list.</summary>
    public int FurniturePageSize { get; init; } = 60;

    /// <summary>Change sets per page of the history.</summary>
    public int HistoryPageSize { get; init; } = 25;

    /// <summary>
    /// How long a change set keeps the rows it changed, in days. Older ones stay listed in the
    /// history but can't be opened or rolled back. Zero keeps them for good.
    /// </summary>
    [LiveSetting]
    public int HistoryDetailDays { get; init; } = 30;

    /// <summary>How long a text read from the database is kept before it is read again, in seconds.</summary>
    public int TextCacheSeconds { get; init; } = 300;

    /// <summary>Texts kept read at most; past it, what was kept is forgotten.</summary>
    public int TextCacheSize { get; init; } = 5000;

    /// <summary>Steps a text that is only another's key (<c>${other.key}</c>) is followed through.</summary>
    public int TextKeyDepth { get; init; } = 8;

    /// <summary>
    /// How often the figure data figures are checked against is compared with the database, in
    /// seconds, and read again when it changed: how soon another server's edit reaches this one.
    /// </summary>
    public int FigureCacheSeconds { get; init; } = 300;

    /// <summary>
    /// How long a client may use <c>/gamedata/&lt;file&gt;/0</c> before asking again, in seconds.
    /// A hashed address never changes, so it is cached for good.
    /// </summary>
    public int CurrentMaxAgeSeconds { get; init; } = 60;
}
