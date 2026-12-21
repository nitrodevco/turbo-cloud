using System.Collections.Immutable;
using Turbo.Primitives.Messages.Outgoing.Notifications;

namespace Turbo.Primitives.Furniture;

/// <summary>
/// What a player is told when the room refuses to put their furni where they dropped it. The stock
/// hotel data configures <c>notification.furni_placement_error</c> as a bubble, and the client
/// reads its text from the <c>message</c> parameter, which names the hotel text to show.
/// </summary>
public static class FurniturePlacementNotifications
{
    /// <summary>The spot does not take the item: a placement or a move that was refused.</summary>
    public const string PLACEMENT_ERROR = "furni_placement_error";

    /// <summary>The <c>message</c> parameter: "Sorry, you cannot place this item here."</summary>
    public const string CANT_SET_ITEM_MESSAGE = "${room.error.cant_set_item}";

    /// <summary>
    /// The <c>message</c> parameter when the player may not build in the room at all: "You don't
    /// have rights to put furniture in here!", Habbo's answer to a placement by a player with
    /// plain room rights (official client capture, PlaceObject 2026-10-13).
    /// </summary>
    public const string CANT_SET_NOT_OWNER_MESSAGE = "${room.error.cant_set_not_owner}";

    /// <summary>
    /// The <c>message</c> parameter when the room already holds as many of the furni's kind as it
    /// may: "You have reached the limit of this type of item per room.", Habbo's answer to a
    /// second Roller Speed Controller (official client capture, 2026-10-18, 1/1).
    /// </summary>
    public const string TYPE_LIMIT_MESSAGE = "${room.error.type_limit}";

    /// <summary>
    /// The <c>message</c> parameter when a player may not pick up a wired variable box: "Only the
    /// room owner and wired variable owner can pick up this furniture." (official hotel texts
    /// 2026-10-12), Habbo's answer to a room admin picking up a variable.
    /// </summary>
    public const string VARIABLE_PERMISSIONS_MESSAGE = "${room.error.variable_permissions}";

    /// <summary>The bubble, showing the hotel text <paramref name="message"/> names.</summary>
    public static NotificationDialogMessageComposer Error(string message) =>
        new()
        {
            NotificationType = PLACEMENT_ERROR,
            Parameters = ImmutableDictionary<string, string>.Empty.Add("message", message),
        };
}
