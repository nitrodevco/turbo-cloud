namespace Turbo.Primitives.Rooms;

/// <summary>
/// The names a full room's line is told to the client with (<c>RoomQueueStatus</c>) and the
/// <c>room.queue.error.&lt;parameter&gt;</c> texts a refusal to queue names (<c>CantConnect</c>
/// reason 3, <c>navigator/IncomingMessages.as onCantConnect</c>).
/// </summary>
public static class RoomQueueCodes
{
    /// <summary>
    /// The lane everyone waits in. With two lanes the client counts an HC member in <c>"c"</c> and
    /// anyone else in this one; with one lane it counts that one
    /// (<c>RoomQueueWidgetHandler.processEvent</c>). Turbo keeps one line, so one lane.
    /// </summary>
    public const string NORMAL_LANE = "d";

    /// <summary>A queue set's name, which the client never reads: the spectators' set.</summary>
    public const string SPECTATOR_SET = "spectators";

    /// <summary>A queue set's name, which the client never reads: the visitors' set.</summary>
    public const string VISITOR_SET = "visitors";

    /// <summary><c>room.queue.error.queue_full</c>: the line is as long as it may be.</summary>
    public const string QUEUE_FULL = "queue_full";

    /// <summary>
    /// <c>room.queue.error.generic</c>: the room no longer lets the player in (a ban, a door
    /// that changed while they waited).
    /// </summary>
    public const string GENERIC = "generic";
}
