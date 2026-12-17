using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Logic.Avatars;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Primitives.Rooms.Object.Avatars;

public interface IRoomPlayer : IRoomAvatar<IRoomPlayer, IRoomPlayerLogic, IRoomPlayerContext>
{
    new IRoomPlayerLogic Logic { get; }
    public PlayerId PlayerId { get; }
    public AvatarGenderType Gender { get; }
    public int AchievementScore { get; }

    /// <summary>The level the player's profile shows, as their summary last said (<c>@level</c>).</summary>
    public int AccountLevel { get; }

    /// <summary>How this player came to be in the room; it does not change while they are here.</summary>
    public RoomEntrySnapshot RoomEntry { get; }
    public void SetRoomEntry(RoomEntrySnapshot entry);

    /// <summary>Codes of the badges the player wears, loaded when the avatar enters.</summary>
    public ImmutableArray<string> BadgeCodes { get; }

    /// <summary>
    /// When this player's Habbo Club membership runs out; null when they hold none. It is the
    /// moment rather than a flag on purpose: a membership that expires while the player stands
    /// in the room then needs nobody to notice and nothing to be pushed, because whoever reads
    /// it compares it against the time they read it.
    /// </summary>
    public DateTime? HabboClubExpiresAt { get; }
    public bool UpdateWithPlayer(PlayerSummarySnapshot snapshot);

    /// <summary>
    /// The group whose badge this player wears, or <c>-1</c>. Wired reads it, the info stand
    /// draws it, and the room sends it on with every avatar; it is on the avatar rather than
    /// fetched per use because both of those are hot paths.
    /// </summary>
    public int GuildId { get; }

    /// <summary>The wearer's rank in that group, as the room messages number it.</summary>
    public WornGuildStatus GuildStatus { get; }

    public string GuildName { get; }

    public void SetFavouriteGuild(int guildId, WornGuildStatus guildStatus, string guildName);

    /// <summary>
    /// What this player is to the group whose homeroom this is, whichever group they wear; none in
    /// a room that is no homeroom. Sent with the avatar and with every update of it.
    /// </summary>
    public RoomGuildStandingType HomeroomStanding { get; }
    public void SetHomeroomStanding(RoomGuildStandingType standing);

    /// <summary>
    /// Every group this player is a member of, the worn one among them, which the group gate asks
    /// as they step up to it. Loaded when the avatar enters and replaced whole when the player
    /// joins or leaves a group.
    /// </summary>
    public IReadOnlySet<GuildId> GuildMemberships { get; }
    public void SetGuildMemberships(IEnumerable<GuildId> guildIds);

    /// <summary>
    /// Whether the effect they wear is a costume of their own, which the costume gate and the
    /// costume hopper ask. An effect the hotel put on them (a ride, a game team) is none.
    /// </summary>
    public bool WearsCostume { get; }

    /// <summary>The costume of theirs they put on, by effect id, or 0 for an effect that is none.</summary>
    public void SetCostume(int effectId);

    /// <summary>
    /// What the player holds, resolved: loaded before the avatar is made, so the moderator flag it
    /// is sent with is right, and replaced when the player's permissions change. Synchronous rights
    /// checks read it; see <c>docs/permissions.md</c> §11.
    /// </summary>
    public ResolvedPermissionsSnapshot Permissions { get; }

    /// <summary>Holds <see cref="PermissionNodes.Room.MODERATE_ANY"/>; the client reads it from the avatar.</summary>
    public bool IsModerator { get; }

    public void SetPermissions(ResolvedPermissionsSnapshot permissions);

    public void SetBadges(ImmutableArray<string> badgeCodes);
    public void SetHabboClubExpiresAt(DateTime? expiresAt);

    /// <summary>
    /// The player's own word filter (Word Filter in their settings): in chat another player says,
    /// this player alone sees each of these words as the hotel's replacement. Any case; loaded
    /// when the avatar enters and replaced whole when the player changes the list.
    /// </summary>
    public IReadOnlySet<string> CustomFilterWords { get; }
    public void SetCustomFilterWords(IEnumerable<string> words);
}
