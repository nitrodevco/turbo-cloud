using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Guilds;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;

namespace Turbo.Guilds.Grains;

/// <summary>
/// The roster: joining, approving, promoting, kicking and blocking.
///
/// This is what the group grain's single-threading is for. Two admins approving the same request
/// arrive here one after the other, and the second finds the rank already changed and is told
/// so, rather than both writing and one silently winning.
///
/// Each change writes the row, updates the roster held here, tells the member's own grain that
/// its cached memberships moved, refreshes their rights in the homeroom, and sends whatever the
/// client needs to redraw. All of it happens in <see cref="AddOrUpdateMemberAsync"/> and
/// <see cref="RemoveMemberAsync"/>, which every one of the operations above goes through, so
/// none of the callers has to remember any of it.
/// </summary>
internal sealed partial class GuildGrain
{
    public async Task<GuildJoinResultSnapshot> JoinAsync(PlayerId playerId, CancellationToken ct)
    {
        if (_state.Guild is not { } guild)
            return GuildJoinResultSnapshot.Failed(GuildJoinFailedType.GroupClosed);

        var rank = GetRank(playerId);

        if (rank == GuildMemberRank.Blocked)
            return GuildJoinResultSnapshot.Failed(GuildJoinFailedType.GroupClosed);

        // Already in, or already waiting: nothing to do and nothing to complain about.
        if (rank is not null)
            return rank == GuildMemberRank.Requested
                ? GuildJoinResultSnapshot.Requested()
                : GuildJoinResultSnapshot.Joined();

        var wanted = guild.Type switch
        {
            GuildType.Regular or GuildType.Open or GuildType.Large => GuildMemberRank.Member,
            GuildType.Exclusive => GuildMemberRank.Requested,
            _ => (GuildMemberRank?)null,
        };

        if (wanted is not { } newRank)
            return GuildJoinResultSnapshot.Failed(GuildJoinFailedType.GroupClosed);

        if (newRank == GuildMemberRank.Member && FreeMemberSlots() == 0)
            return GuildJoinResultSnapshot.Failed(GuildJoinFailedType.GroupFull);

        // The joining player's own limit. Their grain owns that count; it never calls back here,
        // so asking it is safe.
        if (!await CanTakeAnotherGroupAsync(playerId, ct))
            return GuildJoinResultSnapshot.Failed(GuildJoinFailedType.TooManyGroups);

        // The badge is worn by the join handler once the details are out, which is Habbo's order
        // (see JoinHabboGroupMessageHandler).
        await AddOrUpdateMemberAsync(playerId, newRank, ct, wearIfNone: false);

        if (newRank == GuildMemberRank.Requested)
        {
            var requester = await BuildMemberSnapshotAsync(playerId, ct);

            if (requester is not null)
            {
                await _grainFactory.SendComposerToPlayersAsync(
                    ManagerIds(),
                    new GroupMembershipRequestedMessageComposer
                    {
                        GuildId = guild.GuildId,
                        Member = requester,
                    },
                    ct
                );
            }

            return GuildJoinResultSnapshot.Requested();
        }

        // The joiner hears no GuildMembershipUpdated: Habbo answers them with their groups, the
        // details and their profile changed (official client capture 2026-10-13 20:55 and 21:07),
        // which the join handler sends. The managers' members page is not recorded.
        await PublishMembershipUpdatedAsync(playerId, ct, tellMember: false);

        return GuildJoinResultSnapshot.Joined();
    }

    public async Task<GuildMemberMgmtResultSnapshot> ApproveRequestAsync(
        PlayerId actorId,
        PlayerId targetId,
        CancellationToken ct
    )
    {
        if (!CanManage(actorId))
            return GuildMemberMgmtResultSnapshot.Refused();

        var rank = GetRank(targetId);

        if (rank is null)
            return GuildMemberMgmtResultSnapshot.Failed(GuildMemberMgmtFailedType.NoLongerMember);

        if (rank != GuildMemberRank.Requested)
            return GuildMemberMgmtResultSnapshot.Failed(GuildMemberMgmtFailedType.AlreadyAccepted);

        if (FreeMemberSlots() == 0)
            return GuildMemberMgmtResultSnapshot.FailedToJoin(GuildJoinFailedType.GroupFull);

        // Their limit, not this group's, and the hotel words it as being about them: whether
        // they are short of a club membership or have simply run out of room.
        if (!await CanTakeAnotherGroupAsync(targetId, ct))
            return GuildMemberMgmtResultSnapshot.FailedToJoin(
                await _grainFactory.HasActiveClubAsync(targetId, ct)
                    ? GuildJoinFailedType.TargetAtMaxMemberships
                    : GuildJoinFailedType.TargetNotClubMember
            );

        await AddOrUpdateMemberAsync(targetId, GuildMemberRank.Member, ct);
        await PublishMembershipUpdatedAsync(targetId, ct);

        return GuildMemberMgmtResultSnapshot.Success();
    }

    public async Task<GuildMemberMgmtResultSnapshot> RejectRequestAsync(
        PlayerId actorId,
        PlayerId targetId,
        CancellationToken ct
    )
    {
        if (!CanManage(actorId))
            return GuildMemberMgmtResultSnapshot.Refused();

        var rank = GetRank(targetId);

        if (rank is null)
            return GuildMemberMgmtResultSnapshot.Failed(GuildMemberMgmtFailedType.NoLongerMember);

        if (rank != GuildMemberRank.Requested)
            return GuildMemberMgmtResultSnapshot.Failed(GuildMemberMgmtFailedType.AlreadyRejected);

        await RemoveMemberAsync(targetId, ct);

        if (_state.Guild is { } guild)
        {
            await _grainFactory.SendComposerToPlayerAsync(
                actorId,
                new GuildMembershipRejectedMessageComposer
                {
                    GuildId = guild.GuildId,
                    PlayerId = targetId,
                },
                ct
            );
        }

        return GuildMemberMgmtResultSnapshot.Success();
    }

    public async Task<GuildMemberMgmtResultSnapshot> ApproveAllRequestsAsync(
        PlayerId actorId,
        CancellationToken ct
    )
    {
        if (!CanManage(actorId))
            return GuildMemberMgmtResultSnapshot.Refused();

        var pending = _state
            .RankByPlayerId.Where(entry => entry.Value == GuildMemberRank.Requested)
            .Select(entry => PlayerId.Parse(entry.Key))
            .ToList();

        if (pending.Count == 0)
            return GuildMemberMgmtResultSnapshot.Success();

        // Each player's own limit is theirs, so each is asked — but side by side, not one after
        // the other, because the answers do not depend on each other.
        var allowed = await Task.WhenAll(
            pending.Select(async playerId =>
                (playerId, ok: await CanTakeAnotherGroupAsync(playerId, ct))
            )
        );

        var eligible = allowed.Where(x => x.ok).Select(x => x.playerId).ToList();

        // The group's cap applies to a batch exactly as to one approval; whoever does not fit
        // stays requested, and the manager is told the group is full.
        var joining = eligible.Take(FreeMemberSlots()).ToList();
        var result =
            joining.Count < eligible.Count
                ? GuildMemberMgmtResultSnapshot.FailedToJoin(GuildJoinFailedType.GroupFull)
                : GuildMemberMgmtResultSnapshot.Success();

        if (joining.Count == 0)
            return result;

        // One transaction for the lot rather than one per member: approving a busy group's
        // backlog is exactly the case this is for.
        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        {
            var ids = joining.Select(x => x.Value).ToList();

            await dbCtx
                .GuildMembers.Where(x =>
                    x.GuildEntityId == GuildId.Value && ids.Contains(x.PlayerEntityId)
                )
                .ExecuteUpdateAsync(x => x.SetProperty(m => m.Rank, GuildMemberRank.Member), ct);
        }

        foreach (var playerId in joining)
            _state.RankByPlayerId[playerId.Value] = GuildMemberRank.Member;

        await Task.WhenAll(
            joining.Select(playerId =>
                _grainFactory.GetPlayerGuildGrain(playerId).OnMembershipsChangedAsync(ct)
            )
        );

        // The batch wrote its own rows rather than going through AddOrUpdateMemberAsync, so it
        // publishes for itself too.
        foreach (var playerId in joining)
            NotifyHomeroomMemberChanged(playerId);

        await Task.WhenAll(joining.Select(playerId => DropInvitationAsync(playerId, ct)));
        await PublishMembershipsUpdatedAsync(joining, ct);

        return result;
    }

    public async Task<GuildMemberMgmtResultSnapshot> SetAdminAsync(
        PlayerId actorId,
        PlayerId targetId,
        bool isAdmin,
        CancellationToken ct
    )
    {
        // Admins are the owner's to appoint. An admin promoting another admin would let anyone
        // who was ever trusted hand the group around.
        if (_state.Guild is not { } guild || guild.OwnerId != actorId)
            return GuildMemberMgmtResultSnapshot.Refused();

        if (targetId == guild.OwnerId)
            return GuildMemberMgmtResultSnapshot.Refused();

        var rank = GetRank(targetId);

        if (rank is not (GuildMemberRank.Member or GuildMemberRank.Admin))
            return GuildMemberMgmtResultSnapshot.Failed(GuildMemberMgmtFailedType.NoLongerMember);

        await AddOrUpdateMemberAsync(
            targetId,
            isAdmin ? GuildMemberRank.Admin : GuildMemberRank.Member,
            ct
        );

        // The member made or unmade an admin hears nothing from the group: Habbo sends them only
        // the homeroom's rights (YouAreController or YouAreNotController, WiredPermissions,
        // RaidProtectionCapability; official client capture 2026-10-13 21:10), which the
        // homeroom refresh above already does. The other managers' members page is not recorded.
        await PublishMembershipUpdatedAsync(targetId, ct, tellMember: false);

        return GuildMemberMgmtResultSnapshot.Success();
    }

    /// <summary>
    /// Removing somebody, which is also how a member leaves: the client sends the same packet
    /// with itself as the target.
    /// </summary>
    public async Task<GuildMemberMgmtResultSnapshot> KickAsync(
        PlayerId actorId,
        PlayerId targetId,
        bool block,
        CancellationToken ct
    )
    {
        if (_state.Guild is not { } guild)
            return GuildMemberMgmtResultSnapshot.Refused();

        // The owner cannot be removed by anyone, themselves included; they delete the group.
        if (targetId == guild.OwnerId)
            return GuildMemberMgmtResultSnapshot.Refused();

        var leaving = actorId == targetId;

        if (!leaving && !CanManage(actorId))
            return GuildMemberMgmtResultSnapshot.Refused();

        // An admin is the owner's to remove, the same as appointing one.
        if (!leaving && GetRank(targetId) == GuildMemberRank.Admin && guild.OwnerId != actorId)
            return GuildMemberMgmtResultSnapshot.Refused();

        if (GetRank(targetId) is null)
            return GuildMemberMgmtResultSnapshot.Failed(GuildMemberMgmtFailedType.NoLongerMember);

        // Someone removed by another hears nothing from the group: Habbo sends them only the
        // homeroom's rights (WiredPermissions, RaidProtectionCapability) and, if they wore its
        // badge, FavoriteMembershipUpdate with none (official client capture 2026-10-13 20:56 and
        // 21:10, both kicks). Those come from the memberships reload and the homeroom refresh.
        if (block && !leaving && _guildConfig.BlockingEnabled)
        {
            await AddOrUpdateMemberAsync(targetId, GuildMemberRank.Blocked, ct);
            await PublishMembershipUpdatedAsync(targetId, ct, tellMember: false);
        }
        else
        {
            await RemoveMemberAsync(targetId, ct);
            await PublishMemberRemovedAsync(targetId, leaving, ct);
        }

        return GuildMemberMgmtResultSnapshot.Success();
    }

    /// <summary>
    /// What a player who left is told, in Habbo's order: the membership is gone, their profile
    /// (its group list) changed, and the group's details changed (official client capture
    /// 2026-10-13, leaving open group 402778: GuildMembershipRejected, ExtendedProfileChanged,
    /// GroupDetailsChanged in one tick, no GuildMembershipUpdated). A member removed by an admin
    /// gets none of the three (see <see cref="KickAsync"/>). The managers get the same
    /// GuildMembershipRejected, which refreshes an open members page
    /// (GuildMembersWindowCtrl.as:147-153); that part is not recorded.
    /// </summary>
    private async Task PublishMemberRemovedAsync(
        PlayerId playerId,
        bool leaving,
        CancellationToken ct
    )
    {
        if (_state.Guild is not { } guild)
            return;

        var rejected = new GuildMembershipRejectedMessageComposer
        {
            GuildId = guild.GuildId,
            PlayerId = playerId,
        };

        await _grainFactory.SendComposerToPlayersAsync(
            ManagerIds().Where(id => id != playerId),
            rejected,
            ct
        );

        if (!leaving)
            return;

        await _grainFactory.SendComposerToPlayerAsync(playerId, rejected, ct);
        await _grainFactory.SendComposerToPlayerAsync(
            playerId,
            new ExtendedProfileChangedMessageComposer { UserId = playerId.Value },
            ct
        );
        await _grainFactory.SendComposerToPlayerAsync(
            playerId,
            new GroupDetailsChangedMessageComposer { GuildId = guild.GuildId },
            ct
        );
    }

    public async Task<GuildMemberMgmtResultSnapshot> UnblockAsync(
        PlayerId actorId,
        PlayerId targetId,
        CancellationToken ct
    )
    {
        if (!CanManage(actorId))
            return GuildMemberMgmtResultSnapshot.Refused();

        if (GetRank(targetId) != GuildMemberRank.Blocked)
            return GuildMemberMgmtResultSnapshot.Failed(GuildMemberMgmtFailedType.NoLongerMember);

        await RemoveMemberAsync(targetId, ct);

        return GuildMemberMgmtResultSnapshot.Success();
    }

    /// <summary>
    /// A page of the roster. This is the one read that queries rather than answering from the
    /// roster held here: filtering by name needs the players' names, which belong to the players.
    /// </summary>
    public async Task<GuildMemberPageSnapshot?> GetMembersPageAsync(
        PlayerId viewerId,
        int pageIndex,
        string nameFilter,
        GuildMemberSearchType searchType,
        CancellationToken ct
    )
    {
        if (_state.Guild is not { } guild)
            return null;

        var allowedToManage = CanManage(viewerId);

        // Pending, blocked and invited are management views; a client that asks for one without the
        // right to is answered with the whole roster rather than refused.
        var effectiveSearch =
            allowedToManage
            || searchType is GuildMemberSearchType.All or GuildMemberSearchType.Admins
                ? searchType
                : GuildMemberSearchType.All;

        var ranks = effectiveSearch switch
        {
            GuildMemberSearchType.Admins => GuildMemberRanks.ManagingRanks(),
            GuildMemberSearchType.Pending => [GuildMemberRank.Requested],
            GuildMemberSearchType.Blocked => [GuildMemberRank.Blocked],
            _ => GuildMemberRanks.MemberRanks(),
        };

        var pageSize = _guildConfig.MembersPageSize;
        var page = Math.Max(0, pageIndex);
        var filter = nameFilter ?? string.Empty;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        if (effectiveSearch == GuildMemberSearchType.Invited)
        {
            var (invited, invitedRows) = await GetInvitedAsync(dbCtx, page, pageSize, filter, ct);

            return Page(invited, invitedRows);
        }

        var query =
            from member in dbCtx.GuildMembers.AsNoTracking()
            join player in dbCtx.Players.AsNoTracking() on member.PlayerEntityId equals player.Id
            where member.GuildEntityId == GuildId.Value && ranks.Contains(member.Rank)
            select new
            {
                member.PlayerEntityId,
                member.Rank,
                member.CreatedAt,
                player.Name,
                player.Figure,
            };

        if (!string.IsNullOrEmpty(filter))
            query = query.Where(x => x.Name.Contains(filter));

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderBy(x => x.Rank)
            .ThenBy(x => x.PlayerEntityId)
            .Skip(page * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Page(
            total,
            [
                .. rows.Select(row => new GuildMemberSnapshot
                {
                    Rank = row.Rank,
                    PlayerId = PlayerId.Parse(row.PlayerEntityId),
                    PlayerName = row.Name ?? string.Empty,
                    Figure = row.Figure ?? string.Empty,
                    MemberSince = row.CreatedAt,
                }),
            ]
        );

        GuildMemberPageSnapshot Page(int entries, ImmutableArray<GuildMemberSnapshot> members) =>
            new()
            {
                Guild = guild,
                TotalEntries = entries,
                Members = members,
                AllowedToManage = allowedToManage,
                PageSize = pageSize,
                PageIndex = page,
                SearchType = effectiveSearch,
                NameFilter = filter,
            };
    }

    /// <summary>The invited players as rows of the member window, the latest invitation first.</summary>
    private async Task<(int Total, ImmutableArray<GuildMemberSnapshot> Rows)> GetInvitedAsync(
        TurboDbContext dbCtx,
        int page,
        int pageSize,
        string filter,
        CancellationToken ct
    )
    {
        var query =
            from invitation in dbCtx.GuildInvitations.AsNoTracking()
            join player in dbCtx.Players.AsNoTracking()
                on invitation.PlayerEntityId equals player.Id
            where invitation.GuildEntityId == GuildId.Value
            select new
            {
                invitation.Id,
                invitation.PlayerEntityId,
                invitation.CreatedAt,
                player.Name,
                player.Figure,
            };

        if (!string.IsNullOrEmpty(filter))
            query = query.Where(x => x.Name.Contains(filter));

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(x => x.Id)
            .Skip(page * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (
            total,
            [
                .. rows.Select(row => new GuildMemberSnapshot
                {
                    Rank = GuildMemberRank.Invited,
                    PlayerId = PlayerId.Parse(row.PlayerEntityId),
                    PlayerName = row.Name ?? string.Empty,
                    Figure = row.Figure ?? string.Empty,
                    MemberSince = row.CreatedAt,
                    InvitationId = row.Id,
                }),
            ]
        );
    }

    /// <summary>The owner and the group's admins act on members; nobody else does.</summary>
    private bool CanManage(PlayerId actorId) =>
        _state.Guild is { } guild
        && (guild.OwnerId == actorId || GuildMemberRanks.CanManage(GetRank(actorId)));

    /// <summary>
    /// Whether this player has room for another group. The cap is theirs, not the group's, so
    /// their own grain answers it; that grain never calls back here.
    /// </summary>
    private async Task<bool> CanTakeAnotherGroupAsync(PlayerId playerId, CancellationToken ct)
    {
        var membershipsTask = _grainFactory
            .GetPlayerGuildGrain(playerId)
            .GetMembershipCountAsync(ct);
        var clubTask = _grainFactory.HasActiveClubAsync(playerId, ct);

        await Task.WhenAll(membershipsTask, clubTask);

        return await membershipsTask
            < (await clubTask ? _guildConfig.MembershipsMaxWithClub : _guildConfig.MembershipsMax);
    }

    private async Task AddOrUpdateMemberAsync(
        PlayerId playerId,
        GuildMemberRank rank,
        CancellationToken ct,
        bool wearIfNone = true
    )
    {
        var isNewMember =
            GuildMemberRanks.IsMember(rank) && !GuildMemberRanks.IsMember(GetRank(playerId));

        // Someone who becomes a member while wearing no group wears this one: Habbo's join of an
        // open group by an account in no group lists it as the favourite straight away
        // (official client capture 2026-10-13, GuildMemberships favourite:true after joining
        // 402778), the same rule a new group's owner gets.
        var wearsNone =
            wearIfNone
            && isNewMember
            && await _grainFactory.GetPlayerGuildGrain(playerId).GetFavouriteGuildIdAsync(ct)
                is null;

        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        {
            var entity = await dbCtx.GuildMembers.FirstOrDefaultAsync(
                x => x.GuildEntityId == GuildId.Value && x.PlayerEntityId == playerId.Value,
                ct
            );

            if (entity is null)
            {
                dbCtx.GuildMembers.Add(
                    new GuildMemberEntity
                    {
                        GuildEntityId = GuildId.Value,
                        PlayerEntityId = playerId.Value,
                        Rank = rank,
                        IsFavourite = wearsNone,
                    }
                );
            }
            else
            {
                entity.Rank = rank;

                if (wearsNone)
                    entity.IsFavourite = true;
            }

            await dbCtx.SaveChangesAsync(ct);
        }

        _state.RankByPlayerId[playerId.Value] = rank;

        // A block is a rank too: whoever stops being a member stops hearing the chat.
        if (!GuildMemberRanks.IsMember(rank))
            StopListening(playerId);

        await _grainFactory.GetPlayerGuildGrain(playerId).OnMembershipsChangedAsync(ct);

        NotifyHomeroomMemberChanged(playerId);

        if (isNewMember || rank == GuildMemberRank.Blocked)
            await DropInvitationAsync(playerId, ct);
    }

    private async Task RemoveMemberAsync(PlayerId playerId, CancellationToken ct)
    {
        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        {
            await dbCtx
                .GuildMembers.Where(x =>
                    x.GuildEntityId == GuildId.Value && x.PlayerEntityId == playerId.Value
                )
                .ExecuteDeleteAsync(ct);
        }

        _state.RankByPlayerId.Remove(playerId.Value);
        StopListening(playerId);

        await _grainFactory.GetPlayerGuildGrain(playerId).OnMembershipsChangedAsync(ct);

        NotifyHomeroomMemberChanged(playerId);
    }

    /// <summary>The owner and the admins: who hears about a roster change.</summary>
    private List<PlayerId> ManagerIds() =>
        [
            .. _state
                .RankByPlayerId.Where(entry => GuildMemberRanks.CanManage(entry.Value))
                .Select(entry => PlayerId.Parse(entry.Key)),
        ];

    /// <summary>
    /// Tells the group's managers, and the member themselves unless <paramref name="tellMember"/>
    /// is false, that a rank moved.
    /// </summary>
    private Task PublishMembershipUpdatedAsync(
        PlayerId playerId,
        CancellationToken ct,
        bool tellMember = true
    ) => PublishMembershipsUpdatedAsync([playerId], ct, tellMember);

    /// <summary>
    /// <see cref="PublishMembershipUpdatedAsync"/> for several members at once, with their
    /// snapshots read in one go rather than two queries each.
    /// </summary>
    private async Task PublishMembershipsUpdatedAsync(
        IReadOnlyCollection<PlayerId> playerIds,
        CancellationToken ct,
        bool tellMember = true
    )
    {
        if (_state.Guild is not { } guild)
            return;

        var members = await BuildMemberSnapshotsAsync(playerIds, ct);
        var managerIds = ManagerIds();

        await Task.WhenAll(
            members.Select(member =>
                _grainFactory.SendComposerToPlayersAsync(
                    (
                        tellMember
                            ? managerIds.Append(member.PlayerId)
                            : managerIds.Where(id => id != member.PlayerId)
                    )
                        .Distinct()
                        .ToList(),
                    new GuildMembershipUpdatedMessageComposer
                    {
                        GuildId = guild.GuildId,
                        Member = member,
                    },
                    ct
                )
            )
        );
    }

    /// <summary>
    /// The member as a packet carries them. Their name and figure are the player's, so they are
    /// read here rather than kept in the roster.
    /// </summary>
    private async Task<GuildMemberSnapshot?> BuildMemberSnapshotAsync(
        PlayerId playerId,
        CancellationToken ct
    ) => (await BuildMemberSnapshotsAsync([playerId], ct)).FirstOrDefault();

    /// <summary>
    /// <see cref="BuildMemberSnapshotAsync"/> for several players: two queries however many.
    /// A player with no row any more is left out.
    /// </summary>
    private async Task<List<GuildMemberSnapshot>> BuildMemberSnapshotsAsync(
        IReadOnlyCollection<PlayerId> playerIds,
        CancellationToken ct
    )
    {
        var ids = playerIds.Select(x => x.Value).Distinct().ToList();

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var rows = await dbCtx
            .Players.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Figure,
            })
            .ToListAsync(ct);
        var memberSinceByPlayerId = await dbCtx
            .GuildMembers.AsNoTracking()
            .Where(x => x.GuildEntityId == GuildId.Value && ids.Contains(x.PlayerEntityId))
            .Select(x => new { x.PlayerEntityId, x.CreatedAt })
            .ToDictionaryAsync(x => x.PlayerEntityId, x => x.CreatedAt, ct);

        return
        [
            .. rows.Select(row => new GuildMemberSnapshot
            {
                // Somebody just removed keeps the rank the client should draw them as gone from.
                Rank = GetRank(PlayerId.Parse(row.Id)) ?? GuildMemberRank.Requested,
                PlayerId = PlayerId.Parse(row.Id),
                PlayerName = row.Name ?? string.Empty,
                Figure = row.Figure ?? string.Empty,
                // When they are gone the row is gone with them, and the client only needs a date
                // to print; falling back to now beats leaving the field unset.
                MemberSince = memberSinceByPlayerId.TryGetValue(row.Id, out var since)
                    ? since
                    : DateTime.UtcNow,
            }),
        ];
    }
}
