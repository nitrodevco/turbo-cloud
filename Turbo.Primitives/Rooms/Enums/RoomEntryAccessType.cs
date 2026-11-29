namespace Turbo.Primitives.Rooms.Enums;

public enum RoomEntryAccessType
{
    Allowed = 0,
    Banned = 1,
    Full = 2,
    Doorbell = 3,
    PasswordRequired = 4,
    InvalidPassword = 5,

    /// <summary>The room is being deleted and takes no new visitors.</summary>
    Closed = 6,

    /// <summary>
    /// The room holds Builders Club furni that nobody has a membership for any more, so it is
    /// off the navigator and open only to its owner.
    /// </summary>
    HiddenByBuildersClub = 7,

    /// <summary>A new user lobby (<see cref="RoomDoorModeType.NoobLobby"/>), and the player is not new.</summary>
    NewUsersOnly = 8,

    /// <summary>No room has this id (deleted, or never there).</summary>
    NotFound = 9,

    /// <summary>The door lets in the owner's friends only (<see cref="RoomDoorModeType.FriendsOnly"/>), and the player is not one.</summary>
    FriendsOnly = 10,

    /// <summary>
    /// The room is full and nothing else keeps the player out: they may wait in its line for a
    /// place (<c>RoomConfig.QueueEnabled</c>). A full room whose door would not let them in
    /// either is <see cref="Full"/>, as it is with the line switched off.
    /// </summary>
    Queue = 11,
}
