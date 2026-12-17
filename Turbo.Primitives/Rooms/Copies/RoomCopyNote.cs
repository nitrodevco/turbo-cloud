namespace Turbo.Primitives.Rooms.Copies;

/// <summary>Something a copy does not bring over as it was, and how many times.</summary>
public sealed record RoomCopyNote(string Text, int Count);
