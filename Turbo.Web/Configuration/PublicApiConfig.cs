using Turbo.Primitives.Settings;

namespace Turbo.Web.Configuration;

/// <summary>
/// The public API's endpoints (<c>Turbo:Web:PublicApi</c>), the untagged ones of Habbo's OpenAPI
/// document (<c>https://www.habbo.com/api/public/api-docs/</c>): players and their friends,
/// groups, badges, rooms and achievements, a group and its members, a badge's owners, the
/// marketplace's figures, the hot looks and a ping, so a client library written for Habbo works
/// with this hotel's address.
/// </summary>
public sealed class PublicApiConfig
{
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// A room's thumbnail, with <c>{roomId}</c> for its id, such as the navigator's thumbnail
    /// address (Habbo's: <c>.../navigator-thumbnail/hhus/{roomId}.png</c>). Empty leaves
    /// <c>thumbnailUrl</c> out.
    /// </summary>
    [UrlSetting]
    public string RoomThumbnailUrl { get; init; } = "";

    /// <summary>
    /// A room's full-size picture, with <c>{roomId}</c> (Habbo's: <c>.../fullroom-photo/hhus/{roomId}.png</c>).
    /// Empty leaves <c>imageUrl</c> out.
    /// </summary>
    [UrlSetting]
    public string RoomImageUrl { get; init; } = "";

    /// <summary>
    /// The most members <c>/api/public/groups/{id}/members</c> lists: Habbo answered 1000 of a
    /// larger group's (2026-12-13).
    /// </summary>
    public int GroupMembersLimit { get; init; } = 1000;

    /// <summary>
    /// The most furni one <c>/api/public/marketplace/stats/batch</c> call may name, floor and wall
    /// together; a longer one is refused whole. Habbo's limit is not documented (inference).
    /// </summary>
    public int MarketplaceBatchLimit { get; init; } = 100;

    /// <summary>
    /// The file <c>/api/public/api-docs</c> answers: the API's OpenAPI document, which the
    /// server's build writes beside the server (<c>Turbo.Main api-docs</c>). A name alone is a
    /// file in the server's folder; a hotel that writes its own gives a full path. With no such
    /// file the address answers 404. A browser is answered the page beside it, the file of the
    /// same name ending <c>.html</c>, which the build writes too.
    /// </summary>
    [StartupSetting]
    public string DocsFile { get; init; } = "api-docs.json";

    /// <summary>The longest body, in bytes, a marketplace batch call may send.</summary>
    public int MaxBodyBytes { get; init; } = 65536;

    /// <summary>
    /// What <c>/api/public/lists/hotlooks</c> names as the address its looks are drawn at (the
    /// <c>url</c> of its <c>habbos</c> element; Habbo's: <c>/habbo-imaging/avatar/</c>).
    /// </summary>
    public string HotLooksImagingUrl { get; init; } = "/habbo-imaging/avatar/";

    /// <summary>
    /// Sites whose pages may read these endpoints from a browser (CORS): their origins
    /// (<c>https://example.com</c>), or <c>*</c> for any site, never with credentials. Any by
    /// default, as Habbo's: its API answered cross-origin requests for a room from any origin
    /// (browser check, 2026-10-20). An empty list allows none.
    /// </summary>
    public string[] AllowedOrigins { get; init; } = ["*"];
}
