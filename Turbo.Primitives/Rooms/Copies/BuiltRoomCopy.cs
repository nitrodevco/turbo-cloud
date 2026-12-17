namespace Turbo.Primitives.Rooms.Copies;

/// <summary>The room a copy was built as.</summary>
public sealed record BuiltRoomCopy(RoomId RoomId, string Name, RoomCopyPlan Plan);
