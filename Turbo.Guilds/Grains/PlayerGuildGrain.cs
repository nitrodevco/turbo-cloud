using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.Guilds;
using Turbo.Database.Entities.Room;
using Turbo.Database.Extensions;
using Turbo.Guilds.Configuration;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Grains.Guilds;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Rooms;

namespace Turbo.Guilds.Grains;

/// <summary>
/// One player's memberships, the badge they wear, and the making of a new group. It holds ids
/// and asks the guild directory for what each group is called and what its badge is, so the two
/// never hold separate copies of a name that can be edited.
///
/// It talks to the directory rather than to the group grains: a player in four hundred groups
/// would otherwise wake four hundred grains to draw one profile.
///
/// It is keyed by player but lives in the guild module, the way <c>CatalogPurchaseGrain</c> is
/// keyed by player and lives in the catalog: what it enforces are the group system's rules, and
/// those belong with the group system.
///
/// Write-through: a new group and a changed favourite are saved before the state here moves,
/// and memberships are re-read from the rows when a group grain says they changed, so there is
/// nothing to flush on deactivation.
/// </summary>
internal sealed class PlayerGuildGrain : Grain, IPlayerGuildGrain
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly IGrainFactory _grainFactory;
    private readonly GuildConfig _guildConfig;
    private readonly IWordFilter _wordFilter;
    private readonly ILogger<IPlayerGuildGrain> _logger;

    private readonly PlayerGuildLiveState _state;

    private PlayerId PlayerId => _state.PlayerId;

    public PlayerGuildGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IGrainFactory grainFactory,
        IOptions<GuildConfig> guildConfig,
        IWordFilter wordFilter,
        ILogger<IPlayerGuildGrain> logger
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _grainFactory = grainFactory;
        _guildConfig = guildConfig.Value;
        _wordFilter = wordFilter;
        _logger = logger;

        _state = new() { PlayerId = this.GetPlayerId() };
    }

    public override async Task OnActivateAsync(CancellationToken ct)
    {
        try
        {
            await LoadAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load guild memberships for {PlayerId}", PlayerId.Value);

            throw;
        }
    }

    public async Task<ImmutableArray<GuildInfoSnapshot>> GetMembershipsAsync(CancellationToken ct)
    {
        if (_state.RankByGuildId.Count == 0)
            return [];

        var summaries = await _grainFactory
            .GetGuildDirectoryGrain()
            .GetSummariesAsync([.. _state.RankByGuildId.Keys.Select(GuildId.Parse)], ct);

        return
        [
            .. summaries.Select(summary => new GuildInfoSnapshot
            {
                GroupId = summary.GuildId,
                GroupName = summary.Name,
                BadgeCode = summary.BadgeCode,
                PrimaryColor = summary.PrimaryColor,
                SecondaryColor = summary.SecondaryColor,
                Favourite = _state.FavouriteGuildId == summary.GuildId.Value,
                OwnerId = summary.OwnerId,
                HasForum = summary.HasForum,
            }),
        ];
    }

    public Task<GuildId?> GetFavouriteGuildIdAsync(CancellationToken ct) =>
        Task.FromResult(
            _state.FavouriteGuildId is { } guildId ? GuildId.Parse(guildId) : (GuildId?)null
        );

    public Task<WornGuildStatus> GetFavouriteGuildStatusAsync(CancellationToken ct) =>
        Task.FromResult(WornStatus());

    /// <summary>What the badge they wear says they are to its group, for the room.</summary>
    private WornGuildStatus WornStatus() =>
        WornGuildStatuses.FromRank(
            _state.FavouriteGuildId is { } guildId
            && _state.RankByGuildId.TryGetValue(guildId, out var rank)
                ? rank
                : null
        );

    public async Task<GuildCreationInfoSnapshot> GetCreationInfoAsync(CancellationToken ct)
    {
        var directory = _grainFactory.GetGuildDirectoryGrain();

        var roomsTask = GetRoomOptionsAsync(GuildId.Invalid, ct);
        var badgeTask = directory.GetDefaultBadgePartsAsync(ct);

        await Task.WhenAll(roomsTask, badgeTask);

        return new GuildCreationInfoSnapshot
        {
            CostInCredits = _guildConfig.CreationCostInCredits,
            OwnedRooms = await roomsTask,
            BadgeParts = await badgeTask,
        };
    }

    public async Task<ImmutableArray<GuildRoomOptionSnapshot>> GetRoomOptionsAsync(
        GuildId includeGuildRoomOf,
        CancellationToken ct
    )
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var rooms = await dbCtx
            .Rooms.AsNoTracking()
            .Where(x => x.PlayerEntityId == PlayerId.Value)
            .Select(x => new
            {
                x.Id,
                x.Name,
                // One query rather than a second read of room_rights per room.
                HasControllers = dbCtx
                    .Set<RoomRightEntity>()
                    .Any(right => right.RoomEntityId == x.Id),
                TakenByGuildId = dbCtx
                    .Guilds.Where(g => g.RoomEntityId == x.Id)
                    .Select(g => (int?)g.Id)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);

        return
        [
            .. rooms
                .Where(x =>
                    x.TakenByGuildId is null || x.TakenByGuildId == includeGuildRoomOf.Value
                )
                .Select(x => new GuildRoomOptionSnapshot
                {
                    RoomId = RoomId.Parse(x.Id),
                    Name = x.Name ?? string.Empty,
                    HasControllers = x.HasControllers,
                }),
        ];
    }

    public async Task<GuildCreationResultSnapshot> CreateGuildAsync(
        GuildCreationRequestSnapshot request,
        CancellationToken ct
    )
    {
        var directory = _grainFactory.GetGuildDirectoryGrain();

        var name = _wordFilter.FilterAndTruncate(request.Name, _guildConfig.NameMaxLength);

        if (string.IsNullOrWhiteSpace(name))
            return GuildCreationResultSnapshot.Failed(GuildCreationFailureType.InvalidName);

        if (await directory.GetOwnedCountAsync(PlayerId, ct) >= _guildConfig.OwnedGuildsMax)
            return GuildCreationResultSnapshot.Failed(GuildCreationFailureType.TooManyGroups);

        if (await directory.GetGuildOfRoomAsync(request.RoomId, ct) is not null)
            return GuildCreationResultSnapshot.Failed(GuildCreationFailureType.RoomAlreadyHomeroom);

        // The room must be theirs. The wizard only offers rooms they own, so this is the check
        // against a client that sent an id the wizard never showed it.
        var rooms = await GetRoomOptionsAsync(GuildId.Invalid, ct);

        if (!rooms.Any(x => x.RoomId == request.RoomId))
            return GuildCreationResultSnapshot.Failed(GuildCreationFailureType.RoomAlreadyHomeroom);

        if (
            _guildConfig.CreationRequiresClub
            && !await _grainFactory.HasActiveClubAsync(PlayerId, ct)
        )
            return GuildCreationResultSnapshot.Failed(GuildCreationFailureType.ClubRequired);

        var editorData = await directory.GetEditorDataAsync(ct);
        var badgeCode = GuildBadgeCodes.Build(
            GuildBadgeParts.Sanitize(request.BadgeParts, editorData)
        );

        var primaryColorId = GuildBadgeParts.PickColorId(
            editorData.PrimaryColors,
            request.PrimaryColorId
        );
        var secondaryColorId = GuildBadgeParts.PickColorId(
            editorData.SecondaryColors,
            request.SecondaryColorId
        );

        List<WalletDebitRequest> cost =
            _guildConfig.CreationCostInCredits > 0
                ?
                [
                    new WalletDebitRequest
                    {
                        CurrencyKind = CurrencyKind.Credits,
                        Amount = _guildConfig.CreationCostInCredits,
                    },
                ]
                : [];

        var cause = MovementCause.New(MovementCauses.GROUP_CREATE, PlayerId.Value);

        var entity = new GuildEntity
        {
            Name = name,
            Description = _wordFilter.FilterAndTruncate(
                request.Description,
                _guildConfig.DescriptionMaxLength
            ),
            BadgeCode = badgeCode,
            PrimaryColorId = primaryColorId,
            SecondaryColorId = secondaryColorId,
            GuildType = GuildType.Regular,
            RightsLevel = GuildRightsLevel.Admins,
            PlayerEntityId = PlayerId.Value,
            RoomEntityId = request.RoomId.Value,
        };

        var purchase = await _grainFactory.BuyAsync(
            PlayerId,
            cost,
            cause,
            goodsCause => AddGuildAsync(entity, goodsCause, ct),
            _logger,
            ct
        );

        if (!purchase.IsBought)
            return GuildCreationResultSnapshot.Failed(
                purchase.Debit.Succeeded
                    ? GuildCreationFailureType.CreationFailed
                    : GuildCreationFailureType.InsufficientCredits
            );

        _state.RankByGuildId[entity.Id] = GuildMemberRank.Owner;
        _state.FavouriteGuildId ??= entity.Id;

        await directory.OnGuildChangedAsync(
            entity.ToSummarySnapshot(editorData, hasForum: false),
            ct
        );

        await TellRoomOfMembershipsAsync(ct);

        // The homeroom is very likely loaded — the wizard is usually opened from inside it — and
        // last resolved as an ordinary room, so the owner would have none of the rights their own
        // group just gave them. Told rather than awaited, for the reason above.
        _grainFactory
            .GetRoomGrain(RoomId.Parse(entity.RoomEntityId))
            .OnGuildChangedAsync(CancellationToken.None)
            .LogAndForget(_logger, "refresh the homeroom of the new group {GuildId}", entity.Id);

        return GuildCreationResultSnapshot.Success(
            GuildId.Parse(entity.Id),
            RoomId.Parse(entity.RoomEntityId)
        );
    }

    /// <summary>
    /// Writes the group and its owner's membership, and closes the charge that paid for it. Null,
    /// logged, when it could not be written.
    /// </summary>
    private async Task<GuildEntity?> AddGuildAsync(
        GuildEntity entity,
        MovementCause cause,
        CancellationToken ct
    )
    {
        try
        {
            return await _dbCtxFactory.InTransactionAsync(
                async dbCtx =>
                {
                    // The group and its owner's membership are inserted together. Two saves would
                    // let a group exist with nobody in it, and its owner would then stand in their
                    // own homeroom with no rank and so no rights. EF orders the pair and fills the
                    // foreign key itself when the member points at the entity rather than at its id.
                    dbCtx.Guilds.Add(entity);
                    dbCtx.GuildMembers.Add(
                        new GuildMemberEntity
                        {
                            GuildEntity = entity,
                            GuildEntityId = 0,
                            PlayerEntityId = PlayerId.Value,
                            Rank = GuildMemberRank.Owner,
                            // Their first group becomes the badge they wear; a later one does not
                            // take the place of a badge they chose.
                            IsFavourite = _state.FavouriteGuildId is null,
                        }
                    );
                    dbCtx.HandOverPaid(cause);

                    // Before the commit, so the group's id is known whatever becomes of its answer.
                    await dbCtx.SaveChangesAsync(ct);

                    return UnitOfWork.Commit(entity);
                },
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create a group for player {PlayerId}", PlayerId.Value);

            return null;
        }
    }

    public async Task<bool> SetFavouriteGuildAsync(GuildId? guildId, CancellationToken ct)
    {
        // Only a group they are actually in. Clearing is always allowed.
        if (guildId is { } wanted && !_state.RankByGuildId.ContainsKey(wanted.Value))
            return false;

        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        {
            var rows = await dbCtx
                .GuildMembers.Where(x => x.PlayerEntityId == PlayerId.Value && x.IsFavourite)
                .ToListAsync(ct);

            foreach (var row in rows)
                row.IsFavourite = false;

            if (guildId is { } chosen)
            {
                var row = await dbCtx.GuildMembers.FirstOrDefaultAsync(
                    x => x.PlayerEntityId == PlayerId.Value && x.GuildEntityId == chosen.Value,
                    ct
                );

                if (row is not null)
                    row.IsFavourite = true;
            }

            await dbCtx.SaveChangesAsync(ct);
        }

        _state.FavouriteGuildId = guildId?.Value;

        var guild = guildId is { } chosenId
            ? await _grainFactory.GetGuildDirectoryGrain().GetSummaryAsync(chosenId, ct)
            : null;

        await TellRoomOfFavouriteAsync(guild, ct);

        return true;
    }

    public async Task<bool> WearIfNoneAsync(GuildId guildId, CancellationToken ct) =>
        _state.FavouriteGuildId is null && await SetFavouriteGuildAsync(guildId, ct);

    /// <summary>
    /// Tells the room the player is standing in which group badge they now wear, or none.
    /// </summary>
    private async Task TellRoomOfFavouriteAsync(GuildSummarySnapshot? guild, CancellationToken ct)
    {
        var presence = _grainFactory.GetPlayerPresenceGrain(PlayerId);
        var activeRoom = await presence.GetActiveRoomAsync(ct);

        if (activeRoom.RoomId <= 0)
            return;

        // What the player is sent after this (the profile changed, the group they left) follows
        // the room's badge messages, as in Habbo (official client capture 2026-10-13: join 20:55
        // and 21:07, HabboGroupBadges and FavoriteMembershipUpdate before ExtendedProfileChanged;
        // leave 14:23, FavoriteMembershipUpdate before GuildMembershipRejected). The room is not
        // awaited, so the presence holds those back until the room's publish reaches it.
        var hold = await presence.HoldForRoomAsync(ct);

        // Told, not asked, and deliberately not awaited: the room reads this grain when a player
        // walks in (RoomAvatarModule.LoadFavouriteGuildAsync), so awaiting the room from here
        // would let an entry and a badge change arrive together and deadlock the pair.
        _grainFactory
            .GetRoomGrain(activeRoom.RoomId)
            .SetPlayerFavouriteGuildAsync(
                PlayerId,
                guild?.GuildId ?? -1,
                guild is null ? WornGuildStatus.None : WornStatus(),
                guild?.Name ?? string.Empty,
                hold,
                CancellationToken.None
            )
            .LogAndForget(
                _logger,
                "tell room {RoomId} that player {PlayerId} changed group badge",
                activeRoom.RoomId,
                PlayerId.Value
            );
    }

    /// <summary>
    /// Tells the room the player is standing in which groups they are now a member of, so a group
    /// gate there lets them through, or no longer does, without them walking in again.
    /// </summary>
    private async Task TellRoomOfMembershipsAsync(CancellationToken ct)
    {
        var activeRoom = await _grainFactory
            .GetPlayerPresenceGrain(PlayerId)
            .GetActiveRoomAsync(ct);

        if (activeRoom.RoomId <= 0)
            return;

        // Told, not awaited, as the favourite is: the room reads the memberships from this grain
        // when a player walks in (RoomAvatarModule.LoadGuildMembershipsAsync).
        _grainFactory
            .GetRoomGrain(activeRoom.RoomId)
            .SetPlayerGuildMembershipsAsync(
                PlayerId,
                [.. _state.RankByGuildId.Keys.Select(GuildId.Parse)],
                CancellationToken.None
            )
            .LogAndForget(
                _logger,
                "tell room {RoomId} that the groups of player {PlayerId} changed",
                activeRoom.RoomId,
                PlayerId.Value
            );
    }

    public Task<int> GetMembershipCountAsync(CancellationToken ct) =>
        Task.FromResult(_state.RankByGuildId.Count);

    public async Task OnMembershipsChangedAsync(CancellationToken ct)
    {
        var wornBefore = _state.FavouriteGuildId;
        var memberOfBefore = _state.RankByGuildId.Keys.ToHashSet();

        try
        {
            await LoadAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to reload guild memberships for {PlayerId}",
                PlayerId.Value
            );

            return;
        }

        if (!memberOfBefore.SetEquals(_state.RankByGuildId.Keys))
            await TellRoomOfMembershipsAsync(ct);

        // Left, kicked or the group removed: the badge they wore is gone from their memberships;
        // or a first group joined is worn at once. The room draws the change now rather than at
        // their next entry, and the wired group boxes count it.
        if (wornBefore != _state.FavouriteGuildId)
            await TellRoomOfFavouriteAsync(
                _state.FavouriteGuildId is { } worn
                    ? await _grainFactory
                        .GetGuildDirectoryGrain()
                        .GetSummaryAsync(GuildId.Parse(worn), ct)
                    : null,
                ct
            );

        // The messenger lists each group as a group chat. Told, not awaited: the messenger reads
        // the memberships back from this grain, which would wait on this very turn.
        _grainFactory
            .GetPlayerMessengerGrain(PlayerId)
            .OnGuildMembershipsChangedAsync(CancellationToken.None)
            .LogAndForget(
                _logger,
                "tell the messenger of player {PlayerId} its groups changed",
                PlayerId.Value
            );
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var memberships = await dbCtx
            .GuildMembers.AsNoTracking()
            .Where(x =>
                x.PlayerEntityId == PlayerId.Value
                && GuildMemberRanks.MemberRanks().Contains(x.Rank)
            )
            .Select(x => new
            {
                x.GuildEntityId,
                x.Rank,
                x.IsFavourite,
            })
            .ToListAsync(ct);

        _state.RankByGuildId.Clear();
        _state.FavouriteGuildId = null;

        foreach (var membership in memberships)
        {
            _state.RankByGuildId[membership.GuildEntityId] = membership.Rank;

            if (membership.IsFavourite)
                _state.FavouriteGuildId = membership.GuildEntityId;
        }
    }
}
