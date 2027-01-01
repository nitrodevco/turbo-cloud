using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Turbo.Gamedata.Variables;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Guilds.Forums;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// The pictures the client loads from Habbo's image library
/// (<see cref="ClientImageVariables.IMAGE_LIBRARY"/>) outside the reception, by their path under it:
/// what its code names (<see cref="FIXED"/>), what the hotel's variables and window templates
/// address (<c>${image.library.url}catalogue/icon_80.png</c>), and the hotel's featured catalog
/// items' and calendar gifts' pictures. With the reception's (<c>HotelViewPictures.Shown</c>) and
/// those named after what the hotel has (<see cref="ClientGamePictures"/>) it is every picture a
/// client is shown from the library, so a hotel that hosts its library has them all: the client has
/// no other host to fall back on.
/// </summary>
internal static partial class ClientLibraryPictures
{
    /// <summary>
    /// The notification types whose pop-up the client draws its library's
    /// <c>notifications/&lt;type&gt;.png</c> for when nothing gives it a picture
    /// (<c>getNotificationImageUrl</c> in <c>notificationCommands.ts</c>): the Habbo types the server
    /// sends, and one the client raises itself (<c>catalogBuildersClubCommands.ts</c>), that Habbo
    /// has a picture for. Its forums' delivered, access denied and settings updated, its Builders
    /// Club visit denials and its membership in grace have none (checked 2026-12-19).
    /// </summary>
    private static readonly IReadOnlyList<string> NOTIFICATION_TYPES =
    [
        GuildForumNotificationTypes.THREAD_HIDDEN,
        GuildForumNotificationTypes.THREAD_RESTORED,
        GuildForumNotificationTypes.THREAD_LOCKED,
        GuildForumNotificationTypes.THREAD_UNLOCKED,
        GuildForumNotificationTypes.THREAD_PINNED,
        GuildForumNotificationTypes.THREAD_UNPINNED,
        GuildForumNotificationTypes.MESSAGE_HIDDEN,
        GuildForumNotificationTypes.MESSAGE_RESTORED,
        BuildersClubNotifications.ROOM_LOCKED,
        BuildersClubNotifications.ROOM_UNLOCKED,
        "builders_club.membership_expired",
        FurniturePlacementNotifications.PLACEMENT_ERROR,
    ];

    /// <summary>The room plans the client offers a new room in (<c>RoomCreateLayouts.ts</c>), each drawn as <c>newroom/model_&lt;name&gt;.png</c>.</summary>
    private static readonly IReadOnlyList<string> ROOM_MODELS =
    [
        .. "abcdefijklmnghopqruvtwxyz0123456789".Select(x => x.ToString()),
        "snowwar1",
        "snowwar2",
    ];

    /// <summary>
    /// The camera's composite effects and frames, drawn from <c>Habbo-Stories/&lt;name&gt;.png</c>
    /// (<c>cameraEffects.ts</c>).
    /// </summary>
    private static readonly IReadOnlyList<string> CAMERA_PICTURES =
    [
        "shadow_multiply_02",
        "hearts_hardlight_02",
        "texture_overlay",
        "pinky_nrm",
        "stars_hardlight_02",
        "coffee_mpl",
        "security_hardlight",
        "bluemood_mpl",
        "rusty_mpl",
        "alien_hrd",
        "toxic_hrd",
        "misty_hrd",
        "drops_mpl",
        "shiny_hrd",
        "glitter_hrd",
        "frame_gold",
        "frame_gray_4",
        "frame_black_2",
        "frame_wood_2",
        "finger_nrm",
    ];

    /// <summary>
    /// What the client's code names itself: room plans, camera effects, notification pictures, a
    /// group's type icons (<c>NavigatorRoomInfoPopup</c>, <c>GuildType</c> 0 to 4), the targeted
    /// offers' defaults, the talent show's notices, a love lock's two states, the wired chests'
    /// icon and the stars that twinkle over a completed campaign (<c>QuestTwinkleView</c>); and the
    /// pictures the server's wired notices name (<c>WiredConfig.ErrorNoticeImage</c>).
    /// </summary>
    internal static readonly IReadOnlyList<string> FIXED =
    [
        .. ROOM_MODELS.Select(x => $"newroom/model_{x}.png"),
        .. CAMERA_PICTURES.Select(x => $"Habbo-Stories/{x}.png"),
        .. NOTIFICATION_TYPES.Select(NotificationPicture),
        .. Enumerable.Range(0, 5).Select(x => $"guilds/grouptype_icon_{x}.png"),
        "guilds/group_decorate_icon.png",
        "targetedoffers/offer_default.png",
        "targetedoffers/offer_default_icon.png",
        "notifications/habbo_talent_show_stage.png",
        "notifications/habbo_talent_show_audience.png",
        "furniextras/locked_image.png",
        "furniextras/unlocked_image.png",
        "catalogue/icon_80.png",
        .. Enumerable.Range(1, 6).Select(x => $"{ImageLibraryPaths.QUESTS}ach_twinkle{x}.png"),
        .. Enumerable.Range(0, 3).Select(x => $"{ImageLibraryPaths.BADGES}WIRD{x}.png"),
    ];

    /// <summary>The library's folders with a variable of their own, by the variable's name between <c>image.library.</c> and <c>.url</c>.</summary>
    private static readonly IReadOnlyDictionary<string, string> FOLDERS = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["catalogue"] = ImageLibraryPaths.CATALOGUE,
        ["questing"] = ImageLibraryPaths.QUESTS,
        ["dailytasks"] = ImageLibraryPaths.DAILY_TASKS,
        ["badgepart"] = ImageLibraryPaths.BADGE_PARTS,
    };

    private const string NOTIFICATION = "notification.";

    private const string PREVIEW_IMAGE = "targeted.offer.override.preview_image.";

    private const string GIFT_CARD = "catalog.gift_wrapping_new.gift_card";

    /// <summary>
    /// Every picture the client is shown from the library besides the reception's: <see cref="FIXED"/>;
    /// what <paramref name="variables"/> (the hotel's but the reception's, which show a picture only
    /// while a schedule shows them; each as it is kept, as JSON) and <paramref name="templates"/>
    /// (the window templates' texts) address; the type's own picture of a notification variable
    /// that gives none (the client's <c>image</c> from it, or its type's when it has none); the
    /// targeted offers' preview pictures and the gift card the variables name; and the featured
    /// items' and calendar gifts' pictures (<paramref name="pictures"/>, paths under the library).
    /// Each once, as a path under the library.
    /// </summary>
    public static IEnumerable<string> Shown(
        IReadOnlyDictionary<string, string> variables,
        IEnumerable<string> templates,
        IEnumerable<string> pictures
    ) =>
        FIXED
            .Concat(variables.Values.SelectMany(Addressed))
            .Concat(templates.SelectMany(Addressed))
            .Concat(
                variables
                    .Where(x =>
                        x.Key.StartsWith(NOTIFICATION, StringComparison.Ordinal)
                        && !GivesPicture(x.Value)
                    )
                    .Select(x => NotificationPicture(x.Key[NOTIFICATION.Length..]))
            )
            .Concat(
                variables
                    .Where(x => x.Key.StartsWith(PREVIEW_IMAGE, StringComparison.Ordinal))
                    .Select(x => ExternalVariablesFile.TextOf(x.Value))
            )
            .Concat(
                variables.TryGetValue(GIFT_CARD, out var card)
                && ExternalVariablesFile.TextOf(card).Trim() is { Length: > 0 } name
                    ? [$"Giftcards/{name}.png"]
                    : []
            )
            .Concat(pictures)
            .Select(Path)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal);

    /// <summary>
    /// The paths a text addresses under the library, <c>${image.library.url}&lt;path&gt;</c>, wherever
    /// it is in the text: a JSON value's, a window's, inside another value's JSON. One of a folder
    /// with a variable of its own (<c>${image.library.questing.url}quest_done.png</c>) is the
    /// library's under that folder.
    /// </summary>
    internal static IEnumerable<string> Addressed(string text) =>
        LibraryAddress()
            .Matches(text)
            .Where(x =>
                !x.Groups["folder"].Success || FOLDERS.ContainsKey(x.Groups["folder"].Value)
            )
            .Select(x =>
                x.Groups["folder"].Success
                    ? FOLDERS[x.Groups["folder"].Value] + x.Groups["path"].Value.TrimStart('/')
                    : x.Groups["path"].Value
            );

    /// <summary>
    /// Whether a notification variable names its picture: the client lays the object its text holds
    /// over the notification's parameters, and draws the type's own picture only when no
    /// <c>image</c> is among them. A text that is no object gives none.
    /// </summary>
    private static bool GivesPicture(string value)
    {
        try
        {
            return JsonNode.Parse(ExternalVariablesFile.TextOf(value)) is JsonObject notification
                && notification.ContainsKey("image");
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>A notification type's picture: <c>notifications/</c> and the type with each <c>.</c> a <c>_</c>.</summary>
    private static string NotificationPicture(string type) =>
        $"notifications/{type.Replace('.', '_')}.png";

    /// <summary>
    /// A picture's path as the library holds it: without a query, and without the <c>/</c> a few
    /// of Habbo's values start with (<c>${image.library.url}/notifications/reward_1.png</c>, which
    /// the client asks for with two); empty for a full address, a path with a placeholder left in it
    /// or one that leaves the library.
    /// </summary>
    private static string Path(string picture)
    {
        var path = picture.Split('?', '#')[0].Trim().TrimStart('/');

        return
            path.Contains("//", StringComparison.Ordinal)
            || path.Contains("..", StringComparison.Ordinal)
            || path.IndexOfAny(['$', '%', '{', '}', ':']) >= 0
            ? ""
            : path;
    }

    // Up to where a value, an attribute or a JSON string around it ends.
    [GeneratedRegex(
        @"\$\{image\.library\.(?:(?<folder>\w+)\.)?url\}(?<path>[^""'\s,;<>\\]+)",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex LibraryAddress();
}
