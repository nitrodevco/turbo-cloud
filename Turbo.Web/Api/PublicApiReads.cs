using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Texts;
using Turbo.Web.Api.Contracts;
using Turbo.Web.Configuration;

namespace Turbo.Web.Api;

/// <summary>
/// What the public API's endpoints read of the hotel, as Habbo's API shows it: players, their
/// friends, groups, badges, rooms and achievements. Read straight from the database, as the
/// navigator's and the panel's lists are; who is online is asked of the session gateway, and a
/// badge's name and description of the hotel's texts.
/// </summary>
internal sealed class PublicApiReads(
    IDbContextFactory<TurboDbContext> dbContextFactory,
    IOptions<WebConfig> config,
    ISessionGateway sessions,
    IHotelTextProvider texts,
    IAchievementCatalog achievements
)
{
    private const string BADGE_DESC = "badge_desc_";

    /// <summary>Flash <c>HabboLocalizationManager._romanNumerals</c>: a badge's level as <c>%roman%</c>.</summary>
    private static readonly string[] ROMAN_NUMERALS =
    [
        "I",
        "II",
        "III",
        "IV",
        "V",
        "VI",
        "VII",
        "VIII",
        "IX",
        "X",
        "XI",
        "XII",
        "XIII",
        "XIV",
        "XV",
        "XVI",
        "XVII",
        "XVIII",
        "XIX",
        "XX",
        "XXI",
        "XXII",
        "XXIII",
        "XXIV",
        "XXV",
        "XXVI",
        "XXVII",
        "XXVIII",
        "XXIX",
        "XXX",
    ];

    private PublicApiConfig Api => config.Value.PublicApi;

    /// <summary>A player the API may name: system accounts are no players to it.</summary>
    public sealed record Player(
        int Id,
        string Name,
        string Figure,
        string? Motto,
        DateTime CreatedAt,
        DateTime? LastLoginAt,
        bool ProfileHidden
    );

    public Task<Player?> FindPlayerAsync(int playerId, CancellationToken ct) =>
        FindPlayerAsync(player => player.Id == playerId, ct);

    /// <summary>By name, whatever its case, as the hotel finds a name.</summary>
    public Task<Player?> FindPlayerAsync(string name, CancellationToken ct)
    {
        var key = PlayerNames.Key(name);

        return FindPlayerAsync(player => player.NameKey == key, ct);
    }

    private async Task<Player?> FindPlayerAsync(
        Expression<Func<PlayerEntity, bool>> which,
        CancellationToken ct
    )
    {
        var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .Players.AsNoTracking()
            .Where(which)
            .Where(player => !player.IsSystemAccount)
            .OrderBy(player => player.Id)
            .Select(player => new Player(
                player.Id,
                player.Name,
                player.Figure,
                player.Motto,
                player.CreatedAt,
                player.LastLoginAt,
                db.PlayerSettings.Any(x => x.PlayerEntityId == player.Id && x.ProfileHidden)
            ))
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The player as <c>/users</c> shows them. The hotel has no account levels, experience or
    /// star gems: level 1 of none, as the game's own profile says
    /// (<see cref="PlayerAccountLevel.DEFAULT"/>).
    /// </summary>
    public async Task<PublicApiUser> UserAsync(Player player, CancellationToken ct)
    {
        var id = Text(player.Id);

        if (player.ProfileHidden)
            return new PublicApiUser(
                id,
                player.Name,
                player.Figure,
                player.Motto ?? string.Empty,
                null,
                null,
                null,
                false,
                null,
                null,
                null,
                null,
                []
            );

        var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var worn = await db
            .PlayerBadges.AsNoTracking()
            .Where(x => x.PlayerEntityId == player.Id && x.SlotId > 0)
            .OrderBy(x => x.SlotId)
            .Select(x => new { x.BadgeCode, Slot = x.SlotId!.Value })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var badgeTexts = await BadgeTextsAsync([.. worn.Select(x => x.BadgeCode)], ct)
            .ConfigureAwait(false);

        return new PublicApiUser(
            id,
            player.Name,
            player.Figure,
            player.Motto ?? string.Empty,
            OnlineIds().Contains(player.Id),
            // Null for a player who never logged in: left out.
            player.LastLoginAt
                is { } lastLogin
                ? PublicApiResults.UserTime(Utc(lastLogin))
                : null,
            PublicApiResults.UserTime(Utc(player.CreatedAt)),
            true,
            PlayerAccountLevel.DEFAULT,
            0,
            0,
            0,
            [
                .. worn.Select(x => new PublicApiSelectedBadge(
                    x.Slot,
                    x.BadgeCode,
                    badgeTexts[x.BadgeCode].Name,
                    badgeTexts[x.BadgeCode].Description
                )),
            ]
        );
    }

    /// <summary>The player's friends by name, as Habbo lists them; system accounts are left out.</summary>
    public async Task<PublicApiFriend[]> FriendsAsync(int playerId, CancellationToken ct)
    {
        var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        // A friendship is a row each way, so the player's own rows name all their friends.
        var friends = await db
            .MessengerFriends.AsNoTracking()
            .Where(x => x.PlayerEntityId == playerId && !x.FriendPlayerEntity.IsSystemAccount)
            .OrderBy(x => x.FriendPlayerEntity.NameKey)
            .Select(x => new
            {
                x.FriendPlayerEntity.Id,
                x.FriendPlayerEntity.Name,
                x.FriendPlayerEntity.Motto,
                x.FriendPlayerEntity.Figure,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var online = OnlineIds();

        return
        [
            .. friends.Select(x => new PublicApiFriend(
                x.Name,
                x.Motto ?? string.Empty,
                online.Contains(x.Id),
                Text(x.Id),
                x.Figure
            )),
        ];
    }

    /// <summary>The groups the player is in (not those they only asked to join), oldest first.</summary>
    public async Task<PublicApiGroup[]> GroupsOfAsync(int playerId, CancellationToken ct)
    {
        var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var ranks = await db
            .GuildMembers.AsNoTracking()
            .Where(x =>
                x.PlayerEntityId == playerId
                && (
                    x.Rank == GuildMemberRank.Owner
                    || x.Rank == GuildMemberRank.Admin
                    || x.Rank == GuildMemberRank.Member
                )
            )
            .Select(x => new { x.GuildEntityId, x.Rank })
            .ToDictionaryAsync(x => x.GuildEntityId, x => x.Rank, ct)
            .ConfigureAwait(false);

        if (ranks.Count == 0)
            return [];

        var groups = await GroupsAsync(db, [.. ranks.Keys], ct).ConfigureAwait(false);

        return
        [
            .. groups.Select(group =>
                group with
                {
                    // Always false in Habbo's answers; what it would say is not documented.
                    Online = false,
                    IsAdmin =
                        ranks[int.Parse(group.Id, CultureInfo.InvariantCulture)]
                            is GuildMemberRank.Owner
                                or GuildMemberRank.Admin,
                }
            ),
        ];
    }

    public async Task<PublicApiGroup?> GroupAsync(int groupId, CancellationToken ct)
    {
        var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return (await GroupsAsync(db, [groupId], ct).ConfigureAwait(false)).FirstOrDefault();
    }

    private static async Task<List<PublicApiGroup>> GroupsAsync(
        TurboDbContext db,
        List<int> groupIds,
        CancellationToken ct
    )
    {
        var rows = await db
            .Guilds.AsNoTracking()
            .Where(guild => groupIds.Contains(guild.Id))
            .OrderBy(guild => guild.Id)
            .Select(guild => new
            {
                guild.Id,
                guild.Name,
                guild.Description,
                guild.GuildType,
                guild.RoomEntityId,
                guild.BadgeCode,
                // A group names its colours by their number in the palette, not by their row.
                Primary = db
                    .GuildColors.Where(x =>
                        x.Slot == GuildColorSlotType.Primary && x.ColorId == guild.PrimaryColorId
                    )
                    .Select(x => x.Color)
                    .FirstOrDefault(),
                Secondary = db
                    .GuildColors.Where(x =>
                        x.Slot == GuildColorSlotType.Secondary
                        && x.ColorId == guild.SecondaryColorId
                    )
                    .Select(x => x.Color)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. rows.Select(row => new PublicApiGroup(
                Text(row.Id),
                row.Name,
                row.Description,
                GroupTypeOf(row.GuildType),
                Text(row.RoomEntityId),
                row.BadgeCode,
                row.Primary ?? string.Empty,
                row.Secondary ?? string.Empty,
                null,
                null
            )),
        ];
    }

    /// <summary>
    /// Habbo's <c>NORMAL</c>, <c>EXCLUSIVE</c> and <c>CLOSED</c> (all three in one player's groups,
    /// 2026-12-13); the hotel's two other kinds by their own names (inference: Habbo's answers
    /// showed neither).
    /// </summary>
    private static string GroupTypeOf(GuildType type) =>
        type switch
        {
            GuildType.Exclusive => "EXCLUSIVE",
            GuildType.Private => "CLOSED",
            GuildType.Large => "LARGE",
            GuildType.Open => "OPEN",
            _ => "NORMAL",
        };

    /// <summary>
    /// A group's members (not those who only asked to join), in the order they joined, at most
    /// <see cref="PublicApiConfig.GroupMembersLimit"/>; null when there is no such group.
    /// </summary>
    public async Task<PublicApiGroupMember[]?> GroupMembersAsync(int groupId, CancellationToken ct)
    {
        var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        if (!await db.Guilds.AnyAsync(guild => guild.Id == groupId, ct).ConfigureAwait(false))
            return null;

        var members = await db
            .GuildMembers.AsNoTracking()
            .Where(x =>
                x.GuildEntityId == groupId
                && (
                    x.Rank == GuildMemberRank.Owner
                    || x.Rank == GuildMemberRank.Admin
                    || x.Rank == GuildMemberRank.Member
                )
            )
            .OrderBy(x => x.Id)
            .Take(Math.Max(0, Api.GroupMembersLimit))
            .Select(x => new
            {
                x.Rank,
                x.PlayerEntity!.Id,
                x.PlayerEntity.Name,
                x.PlayerEntity.Motto,
                x.PlayerEntity.Figure,
                x.PlayerEntity.Gender,
                x.PlayerEntity.CreatedAt,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var online = OnlineIds();

        return
        [
            .. members.Select(x => new PublicApiGroupMember(
                x.Gender == AvatarGenderType.Female ? "f" : "m",
                x.Motto ?? string.Empty,
                x.Figure,
                PublicApiResults.RoomTime(Utc(x.CreatedAt)),
                Text(x.Id),
                x.Name,
                online.Contains(x.Id),
                x.Rank is GuildMemberRank.Owner or GuildMemberRank.Admin
            )),
        ];
    }

    /// <summary>The player's badges, by code.</summary>
    public async Task<PublicApiBadge[]> BadgesAsync(int playerId, CancellationToken ct)
    {
        var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var codes = await db
            .PlayerBadges.AsNoTracking()
            .Where(x => x.PlayerEntityId == playerId)
            .OrderBy(x => x.BadgeCode)
            .Select(x => x.BadgeCode)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var badgeTexts = await BadgeTextsAsync(codes, ct).ConfigureAwait(false);

        return
        [
            .. codes.Select(code => new PublicApiBadge(
                code,
                badgeTexts[code].Name,
                badgeTexts[code].Description
            )),
        ];
    }

    /// <summary>How many players have the badge, with its texts; a badge nobody has, or no badge at all, has 0.</summary>
    public async Task<PublicApiBadgeOwners> BadgeOwnersAsync(string badgeCode, CancellationToken ct)
    {
        var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var owners = await db
            .PlayerBadges.CountAsync(x => x.BadgeCode == badgeCode, ct)
            .ConfigureAwait(false);
        var (name, description) = (await BadgeTextsAsync([badgeCode], ct).ConfigureAwait(false))[
            badgeCode
        ];

        return new PublicApiBadgeOwners(owners, name, description);
    }

    /// <summary>
    /// Each badge's name and description as the client words them (Flash
    /// <c>HabboLocalizationManager.getBadgeName</c> / <c>getBadgeDesc</c>): its own text, else its
    /// base's (the code without its level), with <c>%roman%</c> the level and <c>%limit%</c> what
    /// the achievement level it belongs to asks. A badge without a name is named by its code and
    /// one without a description has an empty one, as Habbo's API answers an unknown badge.
    /// </summary>
    private async Task<Dictionary<string, (string Name, string Description)>> BadgeTextsAsync(
        IReadOnlyCollection<string> codes,
        CancellationToken ct
    )
    {
        var found = new Dictionary<string, (string, string)>(StringComparer.Ordinal);

        if (codes.Count == 0)
            return found;

        var hotel = await texts
            .GetTextsAsync(
                codes
                    .SelectMany(code => new[] { code, AchievementBadgeCodes.BaseOf(code) })
                    .SelectMany(code =>
                        new[] { AchievementBadgeCodes.NAME_KEY + code, BADGE_DESC + code }
                    )
                    .Distinct(StringComparer.Ordinal),
                ct
            )
            .ConfigureAwait(false);
        var limits = achievements
            .Current.SelectMany(x => x.Levels)
            .GroupBy(x => x.BadgeCode, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.First().Requirement, StringComparer.Ordinal);

        foreach (var code in codes)
        {
            var baseCode = AchievementBadgeCodes.BaseOf(code);
            var level =
                baseCode.Length < code.Length
                && int.TryParse(
                    code.AsSpan(baseCode.Length),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var parsed
                )
                    ? parsed
                    : 1;
            var roman = level is >= 1 and <= 30 ? ROMAN_NUMERALS[level - 1] : string.Empty;
            var limit = Text(limits.GetValueOrDefault(code));

            string Worded(string prefix, string none) =>
                hotel.TryGetText(prefix + code, out var text)
                || hotel.TryGetText(prefix + baseCode, out text)
                    ? text.Replace("%roman%", roman, StringComparison.Ordinal)
                        .Replace("%limit%", limit, StringComparison.Ordinal)
                    : none;

            found[code] = (
                Worded(AchievementBadgeCodes.NAME_KEY, code),
                Worded(BADGE_DESC, string.Empty)
            );
        }

        return found;
    }

    /// <summary>
    /// Every achievement the hotel publishes, by id, with what each level asks. A disabled one is
    /// not published: Habbo's list holds only <c>ENABLED</c>, <c>OFF_SEASON</c> and
    /// <c>ARCHIVED</c> ones (2026-12-13).
    /// </summary>
    public PublicApiAchievementLevels[] Achievements() =>
        [
            .. Published()
                .Select(x => new PublicApiAchievementLevels(
                    AchievementOf(x),
                    [
                        .. x.Levels.Select(
                            (level, index) =>
                                new PublicApiLevelRequirement(index + 1, level.Requirement)
                        ),
                    ]
                )),
        ];

    /// <summary>
    /// The player's standing in every published achievement they have counted anything towards:
    /// the level reached (0 while the first is still ahead, as Habbo lists those too) and the
    /// count so far in the achievement's own unit.
    /// </summary>
    public async Task<PublicApiPlayerAchievement[]> AchievementsOfAsync(
        int playerId,
        CancellationToken ct
    )
    {
        var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var progress = await db
            .AchievementProgress.AsNoTracking()
            .Where(x => x.PlayerId == playerId)
            .Select(x => new
            {
                x.AchievementId,
                x.EarnedLevel,
                x.Value,
            })
            .ToDictionaryAsync(x => x.AchievementId, ct)
            .ConfigureAwait(false);

        return
        [
            .. Published()
                .Where(x => progress.ContainsKey(x.Id))
                .Select(x => new PublicApiPlayerAchievement(
                    AchievementOf(x),
                    progress[x.Id].EarnedLevel,
                    progress[x.Id].Value / Math.Max(1, x.UnitDivisor)
                )),
        ];
    }

    private IEnumerable<AchievementDefinition> Published() =>
        achievements.Current.Where(x => x.State != AchievementState.Disabled).OrderBy(x => x.Id);

    private static PublicApiAchievement AchievementOf(AchievementDefinition definition) =>
        new(
            definition.Id,
            definition.Key,
            definition.ActiveFromUtc?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            definition.State switch
            {
                AchievementState.Archived => "ARCHIVED",
                AchievementState.OffSeason => "OFF_SEASON",
                // Habbo's list shows no wired-controlled one; named as the others are (inference).
                AchievementState.WiredControlled => "WIRED_CONTROLLED",
                _ => "ENABLED",
            },
            definition.Category
        );

    /// <summary>
    /// The rooms the navigator lists to anyone (not invisible and not hidden by Builders Club,
    /// inference) among those <paramref name="which"/> picks, oldest first.
    /// </summary>
    public async Task<PublicApiRoom[]> RoomsAsync(
        Expression<Func<RoomEntity, bool>> which,
        CancellationToken ct
    )
    {
        var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var rows = await db
            .Rooms.AsNoTracking()
            .Where(which)
            .Where(room => room.DoorMode != RoomDoorModeType.Invisible && !room.HiddenByBc)
            .OrderBy(room => room.Id)
            .Select(room => new
            {
                room.Id,
                room.Name,
                room.Description,
                room.CreatedAt,
                room.Tags,
                room.PlayersMax,
                room.HideOwner,
                OwnerId = room.PlayerEntityId,
                OwnerName = room.PlayerEntity.Name,
                CategoryName = room.NavigatorFlatCategoryEntity == null
                    ? null
                    : room.NavigatorFlatCategoryEntity.Name,
                CategoryKey = room.NavigatorFlatCategoryEntity == null
                    ? null
                    : room.NavigatorFlatCategoryEntity.GlobalCategory,
                room.Score,
                room.StaffPick,
                room.DoorMode,
                GuildId = db
                    .Guilds.Where(guild => guild.RoomEntityId == room.Id)
                    .Select(guild => (int?)guild.Id)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. rows.Select(row => new PublicApiRoom(
                row.Id,
                row.Name,
                row.Description ?? string.Empty,
                PublicApiResults.RoomTime(Utc(row.CreatedAt)),
                row.GuildId?.ToString(CultureInfo.InvariantCulture),
                [.. RoomTags.Parse(row.Tags)],
                row.PlayersMax,
                !row.HideOwner,
                row.HideOwner ? null : row.OwnerName,
                row.HideOwner ? null : Text(row.OwnerId),
                CategoryOf(row.CategoryKey, row.CategoryName),
                UrlOf(Api.RoomThumbnailUrl, row.Id),
                UrlOf(Api.RoomImageUrl, row.Id),
                row.Score,
                // The navigator's official rooms (inference: the capture's own room says false).
                row.StaffPick,
                DoorModeOf(row.DoorMode),
                Text(row.Id)
            )),
        ];
    }

    /// <summary>
    /// The category's text key, as Flash names it (<c>FlatCategory.visibleName</c>): its global
    /// key's <c>navigator.flatcategory.global.*</c>, else its own name.
    /// </summary>
    private static string[] CategoryOf(string? globalKey, string? name) =>
        !string.IsNullOrEmpty(globalKey) ? [$"navigator.flatcategory.global.{globalKey}"]
        : !string.IsNullOrEmpty(name) ? [name]
        : [];

    /// <summary>
    /// The capture's <c>"open"</c>; the others by the hotel's text keys
    /// (<c>navigator.roomsettings.doormode.doorbell|password|invisible</c>) and Flash's
    /// <c>RoomSettingsData.DOOR_MODE_NOOBS_ONLY</c>; friends only by build 116's
    /// <c>roomsettings.access_rights.friends</c> (inference: only "open" is recorded).
    /// </summary>
    private static string DoorModeOf(RoomDoorModeType doorMode) =>
        doorMode switch
        {
            RoomDoorModeType.Locked => "doorbell",
            RoomDoorModeType.Password => "password",
            RoomDoorModeType.Invisible => "invisible",
            RoomDoorModeType.NoobLobby => "noobs_only",
            RoomDoorModeType.FriendsOnly => "friends",
            _ => "open",
        };

    private static string? UrlOf(string template, int roomId) =>
        string.IsNullOrEmpty(template)
            ? null
            : template.Replace("{roomId}", Text(roomId), StringComparison.Ordinal);

    private HashSet<int> OnlineIds() => [.. sessions.GetOnlinePlayerIds().Select(x => x.Value)];

    private static DateTime Utc(DateTime stored) => DateTime.SpecifyKind(stored, DateTimeKind.Utc);

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
