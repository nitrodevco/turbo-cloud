using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;

namespace Turbo.Primitives.Networking.Features;

/// <summary>
/// The features of Habbo's own protocol a client says it understands, as names at the end of
/// its <c>ClientHelloMessage</c>: each stands for newer packet layouts, and a client that sends
/// no list reads the older ones. They are Habbo's, and not the extensions Turbo offers a client
/// that asks (<see cref="Capabilities.ClientCapabilities"/>). See <c>docs/client-features.md</c>.
/// </summary>
public static class ClientFeatures
{
    /// <summary>
    /// Build 116's layout of the room's user packets: a real user of
    /// <c>UsersMessageComposer</c> carries what they wear that is a collectible, and each entry
    /// of <c>UserUpdateMessageComposer</c> ends with one more integer.
    /// Both say what the user is to the group whose homeroom the room is.
    /// </summary>
    public const string AVATAR_COLLECTIBLES = "avatar_collectibles";

    /// <summary>
    /// Build 153: the client has the avatar switcher, and reads the player's avatar id at the end
    /// of <c>UserObjectMessage</c>; with one there it shows the button that opens it.
    /// </summary>
    public const string AVATAR_MANAGEMENT = "avatar_management";

    /// <summary>
    /// Build 153: the client reads <c>AvatarManagementStateMessageComposer</c>, which shows or
    /// hides that button. It changes no layout.
    /// </summary>
    public const string AVATAR_MANAGEMENT_STATE = "avatar_management_state";

    /// <summary>
    /// Build 153: a list of avatars ends with the free slots nothing can be made in now, one more
    /// integer in <c>AvatarListMessageComposer</c>.
    /// </summary>
    public const string AVATAR_ROSTER_CAPACITY = "avatar_roster_capacity";

    /// <summary>
    /// The client has build 116's paid name change window. It changes no layout: such a session
    /// is sent the offer and the reserved names, which it never asks for, with its user object.
    /// </summary>
    public const string PAID_NAME_CHANGE = "paid_name_change";
    public const string PET_INVENTORY_LOCATIONS = "pet_inventory_locations";
    public const string PRIVATE_MARKETPLACE_OFFERS = "private_marketplace_offers";

    /// <summary>
    /// A moodlight preset says whether furni keep their own lights: one more boolean a preset
    /// in <c>RoomDimmerPresetsMessageComposer</c>.
    /// </summary>
    public const string ROOM_DIMMER_LIGHTS = "room_dimmer_lights";

    /// <summary>
    /// Build 137: a sound machine's list of songs says which machine it is, one more integer at
    /// the end of <c>PlayListMessageComposer</c>.
    /// </summary>
    public const string TRAX_PLAYLIST_MACHINE_ID = "trax_playlist_machine_id";

    /// <summary>
    /// The most names one hello is read for; the rest of a longer list is ignored. A protocol
    /// bound against a hostile count, not a tunable.
    /// </summary>
    public const int MAX_ADVERTISED = 64;

    /// <summary>The longest name kept from a hello; a longer one is dropped.</summary>
    public const int MAX_NAME_LENGTH = 64;

    /// <summary>Every feature name the server knows.</summary>
    public static readonly FrozenSet<string> KNOWN = FrozenSet.ToFrozenSet(
        [
            AVATAR_COLLECTIBLES,
            AVATAR_MANAGEMENT,
            AVATAR_MANAGEMENT_STATE,
            AVATAR_ROSTER_CAPACITY,
            PAID_NAME_CHANGE,
            PET_INVENTORY_LOCATIONS,
            PRIVATE_MARKETPLACE_OFFERS,
            ROOM_DIMMER_LIGHTS,
            TRAX_PLAYLIST_MACHINE_ID,
        ],
        StringComparer.Ordinal
    );

    /// <summary>The names in <paramref name="advertised"/> the server knows; the rest are dropped.</summary>
    public static FrozenSet<string> Known(IEnumerable<string> advertised) =>
        advertised.Where(KNOWN.Contains).ToFrozenSet(StringComparer.Ordinal);
}
