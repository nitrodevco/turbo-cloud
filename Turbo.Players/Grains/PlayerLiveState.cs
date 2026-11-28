using System;
using Turbo.Primitives.Badges;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Players.Grains;

internal sealed class PlayerLiveState
{
    public required PlayerId PlayerId { get; init; }
    public string Name { get; set; } = string.Empty;
    public string Motto { get; set; } = string.Empty;
    public string Figure { get; set; } = string.Empty;
    public AvatarGenderType Gender { get; set; } = AvatarGenderType.Male;

    /// <summary>
    /// The numbered clothing in <see cref="Figure"/>, read again whenever the look is set or
    /// fitted (which is also what a change to the clothing they own ends in).
    /// </summary>
    public AvatarCollectiblesSnapshot Collectibles { get; set; } = AvatarCollectiblesSnapshot.NONE;
    public int AchievementScore { get; set; } = 0;
    public int AchievementLevel { get; set; }

    /// <summary>Told by the inventory once the badges are loaded; none until then.</summary>
    public int BadgesRank { get; set; } = BadgeRanks.NONE;
    public bool IsOnline { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastUpdated { get; set; } = DateTime.UtcNow;

    /// <summary>When the player last opened a session (UTC), for the profile; null if never.</summary>
    public DateTime? LastLoginAtUtc { get; set; }
    public int RespectPoints { get; set; } = 0;
    public int RespectsLeft { get; set; } = 0;
    public int PetRespectsLeft { get; set; } = 0;
    public int RespectReplenishesLeft { get; set; } = 0;
    public DateTime? RespectResetDate { get; set; } = null;
}
