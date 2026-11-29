namespace Turbo.Primitives.Rooms.Enums;

/// <summary>
/// The two ways to wait in a full room's line, as the client numbers them: a queue set's target
/// in <c>RoomQueueStatus</c> and the target of <c>ChangeQueue</c>. The client draws a set with
/// any other target as nothing (<c>RoomQueueWidgetHandler.processEvent</c>).
/// </summary>
public enum RoomQueueTargetType
{
    /// <summary>Waiting while watching the room, with no avatar in it.</summary>
    Spectator = 1,

    /// <summary>Waiting blind, for a place to walk in.</summary>
    Visitor = 2,
}
