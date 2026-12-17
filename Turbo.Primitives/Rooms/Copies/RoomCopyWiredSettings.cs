namespace Turbo.Primitives.Rooms.Copies;

/// <summary>Who may change and read the room's wired (the client's permission bits) and the clock its boxes go by.</summary>
public sealed record RoomCopyWiredSettings
{
    public int ModifyMask { get; init; }
    public int ReadMask { get; init; }

    /// <summary>A time zone name; empty when the owner never chose one.</summary>
    public string? Timezone { get; init; }
}
