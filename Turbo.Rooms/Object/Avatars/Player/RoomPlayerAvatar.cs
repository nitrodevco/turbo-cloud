using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using Turbo.Primitives.Badges;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Logic.Avatars;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Rooms.Object.Avatars.Player;

public sealed class RoomPlayerAvatar
    : RoomAvatar<IRoomPlayer, IRoomPlayerLogic, IRoomPlayerContext>,
        IRoomPlayer
{
    public override RoomObjectType AvatarType { get; } = RoomObjectType.Player;

    public required PlayerId PlayerId { get; init; }
    public AvatarGenderType Gender { get; private set; } = AvatarGenderType.Male;
    public ImmutableArray<string> BadgeCodes { get; private set; } = [];
    public DateTime? HabboClubExpiresAt { get; private set; }

    /// <summary>The player's place on the total badges board, as their summary last said.</summary>
    public int BadgesRank { get; private set; } = BadgeRanks.NONE;
    public int AchievementScore { get; private set; }

    /// <summary>The numbered clothing in the player's figure, as their summary last said.</summary>
    public AvatarCollectiblesSnapshot Collectibles { get; private set; } =
        AvatarCollectiblesSnapshot.NONE;
    public int AccountLevel { get; private set; } = PlayerAccountLevel.DEFAULT;
    public RoomEntrySnapshot RoomEntry { get; private set; } = RoomEntrySnapshot.Default;

    public void SetRoomEntry(RoomEntrySnapshot entry) => RoomEntry = entry;

    public int GuildId { get; private set; } = -1;
    public WornGuildStatus GuildStatus { get; private set; } = WornGuildStatus.None;
    public string GuildName { get; private set; } = string.Empty;
    public string SwimFigure { get; init; } = string.Empty;
    public ResolvedPermissionsSnapshot Permissions { get; private set; } =
        ResolvedPermissionsSnapshot.EMPTY;

    public bool IsModerator => Permissions.Has(PermissionNodes.Room.MODERATE_ANY);

    /// <summary>
    /// The player's own look while they wear another in this room only (a football gate's kit),
    /// or null. Nothing of the kit is saved: leaving the room leaves it behind.
    /// </summary>
    public string? OwnFigure { get; private set; }

    /// <summary>Puts a look on the avatar for this room only, the player's own kept under it.</summary>
    public void WearInRoom(string figure)
    {
        OwnFigure ??= Figure;
        Figure = figure;
    }

    /// <summary>Back to the player's own look; false when they wore no other.</summary>
    public bool TakeOffInRoom()
    {
        if (OwnFigure is null)
            return false;

        Figure = OwnFigure;
        OwnFigure = null;

        return true;
    }

    public bool UpdateWithPlayer(PlayerSummarySnapshot snapshot)
    {
        Name = snapshot.Name;
        Motto = snapshot.Motto;
        Figure = snapshot.Figure;
        // A look the player saved is the one they wear: it takes a room's kit off.
        OwnFigure = null;
        Gender = snapshot.Gender;
        BadgesRank = snapshot.BadgesRank;
        Collectibles = snapshot.Collectibles;
        AchievementScore = snapshot.AchievementScore;
        AccountLevel = snapshot.AccountLevel;

        return true;
    }

    public void SetFavouriteGuild(int guildId, WornGuildStatus guildStatus, string guildName)
    {
        GuildId = guildId;
        GuildStatus = guildStatus;
        GuildName = guildName;
    }

    public RoomGuildStandingType HomeroomStanding { get; private set; }

    public void SetHomeroomStanding(RoomGuildStandingType standing)
    {
        if (HomeroomStanding == standing)
            return;

        HomeroomStanding = standing;

        // It travels in the avatar's update, so a change has to reach the room.
        MarkDirty();
    }

    public IReadOnlySet<GuildId> GuildMemberships { get; private set; } = FrozenSet<GuildId>.Empty;

    public void SetGuildMemberships(IEnumerable<GuildId> guildIds) =>
        GuildMemberships = guildIds.ToFrozenSet();

    private int _costumeEffectId;

    // By the effect worn now, so nothing has to be told when the costume comes off or the hotel
    // puts an effect of its own on.
    public bool WearsCostume => EffectId > 0 && EffectId == _costumeEffectId;

    public void SetCostume(int effectId) => _costumeEffectId = effectId;

    public void SetPermissions(ResolvedPermissionsSnapshot permissions)
    {
        var wasModerator = IsModerator;

        Permissions = permissions;

        // The flag travels in the avatar snapshot, so a change has to reach the room.
        if (IsModerator != wasModerator)
            MarkDirty();
    }

    public void SetBadges(ImmutableArray<string> badgeCodes) => BadgeCodes = badgeCodes;

    public void SetHabboClubExpiresAt(DateTime? expiresAt) => HabboClubExpiresAt = expiresAt;

    public IReadOnlySet<string> CustomFilterWords { get; private set; } = FrozenSet<string>.Empty;

    public void SetCustomFilterWords(IEnumerable<string> words) =>
        CustomFilterWords = words.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    protected override RoomPlayerAvatarSnapshot BuildSnapshot()
    {
        return new()
        {
            AvatarType = AvatarType,
            WebId = PlayerId.Value,
            Name = Name,
            Motto = Motto,
            Figure = Figure,
            ObjectId = ObjectId,
            X = X,
            Y = Y,
            Z = Z,
            BodyRotation = Rotation,
            HeadRotation = HeadRotation,
            JumpPower = JumpPower,
            Status = BuildStatusString(),
            Gender = Gender,
            DanceType = DanceType,
            EffectId = ShownEffectId,
            IsIdle = IsIdle,
            GroupId = GuildId,
            GroupStatus = GuildStatus,
            GroupName = GuildName,
            SwimFigure = SwimFigure,
            // `RoomUserData.activityPoints` is the achievement score: the infostand's score row.
            ActivityPoints = AchievementScore,
            IsModerator = IsModerator,
            BadgesRank = BadgesRank,
            Collectibles = Collectibles,
            HomeroomStanding = HomeroomStanding,
        };
    }
}
