using System;

namespace Turbo.Primitives.Rooms.Object.Avatars;

/// <summary>Questions about a player's avatar that several room systems ask the same way.</summary>
public static class RoomPlayerExtensions
{
    /// <summary>
    /// Whether the player holds a Habbo Club membership at <paramref name="now"/>, the room's
    /// clock. The avatar keeps the moment theirs runs out rather than a flag, so a membership
    /// that lapses while they stand in the room needs nothing pushed: whoever asks compares it
    /// with the time they ask.
    /// </summary>
    public static bool HasHabboClubAt(this IRoomPlayer player, DateTimeOffset now) =>
        player.HabboClubExpiresAt is { } expiresAt && expiresAt > now.UtcDateTime;
}
