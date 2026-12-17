using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Extensions;
using Turbo.Guilds.Configuration;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;

namespace Turbo.Guilds;

/// <summary>
/// Reads the lists of the groups window from the rows, which the group grains write through, so
/// no grain has to be woken for a group that is only listed. The trending groups are the
/// directory's, which counts the joins when it reloads.
/// </summary>
internal sealed class GuildOverviewService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<GuildConfig> guildConfig,
    IGrainFactory grainFactory
) : IGuildOverviewService
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory = dbCtxFactory;
    private readonly GuildConfig _guildConfig = guildConfig.Value;
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async Task<GuildOverviewPageSnapshot?> GetPageAsync(
        PlayerId playerId,
        GuildOverviewCategoryType category,
        int pageIndex,
        int pageSize,
        string query,
        CancellationToken ct
    )
    {
        if (
            pageSize < 1
            || pageSize > _guildConfig.OverviewPageSizeMax
            || pageIndex < 0
            || pageIndex > int.MaxValue / pageSize
        )
            return null;

        // No name is longer than this, and neither is a search the client sends.
        var name = query.Trim();

        if (name.Length > _guildConfig.NameMaxLength)
            name = name[.._guildConfig.NameMaxLength];

        var page = new PageRequest(pageIndex * pageSize, pageSize, name);

        return category switch
        {
            GuildOverviewCategoryType.All => await GetMembershipsAsync(
                    playerId,
                    GuildMemberRanks.MemberRanks(),
                    page,
                    ct
                )
                .ConfigureAwait(false),
            GuildOverviewCategoryType.Owned => await GetMembershipsAsync(
                    playerId,
                    [GuildMemberRank.Owner],
                    page,
                    ct
                )
                .ConfigureAwait(false),
            GuildOverviewCategoryType.Administrated => await GetMembershipsAsync(
                    playerId,
                    [GuildMemberRank.Admin],
                    page,
                    ct
                )
                .ConfigureAwait(false),
            GuildOverviewCategoryType.Invitations => await GetInvitationsAsync(playerId, page, ct)
                .ConfigureAwait(false),
            GuildOverviewCategoryType.Trending => await GetTrendingAsync(playerId, page, ct)
                .ConfigureAwait(false),
            GuildOverviewCategoryType.New => await GetNewAsync(playerId, page, ct)
                .ConfigureAwait(false),
            _ => null,
        };
    }

    /// <summary>The player's groups in which they hold one of these ranks, by name.</summary>
    private async Task<GuildOverviewPageSnapshot> GetMembershipsAsync(
        PlayerId playerId,
        GuildMemberRank[] ranks,
        PageRequest page,
        CancellationToken ct
    )
    {
        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var query = dbCtx
            .GuildMembers.AsNoTracking()
            .Where(x => x.PlayerEntityId == playerId.Value && ranks.Contains(x.Rank));

        if (page.Query.Length > 0)
            query = query.Where(x => x.GuildEntity!.Name.Contains(page.Query));

        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var guildIds = await query
            .OrderBy(x => x.GuildEntity!.Name)
            .ThenBy(x => x.GuildEntityId)
            .Skip(page.Skip)
            .Take(page.Take)
            .Select(x => x.GuildEntityId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var guilds = await LoadAsync(dbCtx, playerId, guildIds, ct).ConfigureAwait(false);

        return new GuildOverviewPageSnapshot
        {
            TotalEntries = total,
            Entries =
            [
                .. guildIds
                    .Where(guilds.ContainsKey)
                    .Select(id => new GuildOverviewEntrySnapshot { Guild = guilds[id].Overview }),
            ],
        };
    }

    /// <summary>The player's open invitations, the latest first.</summary>
    private async Task<GuildOverviewPageSnapshot> GetInvitationsAsync(
        PlayerId playerId,
        PageRequest page,
        CancellationToken ct
    )
    {
        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var query = dbCtx
            .GuildInvitations.AsNoTracking()
            .Where(x => x.PlayerEntityId == playerId.Value);

        if (page.Query.Length > 0)
            query = query.Where(x => x.GuildEntity!.Name.Contains(page.Query));

        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var invitations = await query
            .OrderByDescending(x => x.Id)
            .Skip(page.Skip)
            .Take(page.Take)
            .Select(x => new
            {
                x.Id,
                x.GuildEntityId,
                InviterId = x.InviterEntityId ?? 0,
                InviterName = x.InviterEntity == null ? string.Empty : x.InviterEntity.Name,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var guilds = await LoadAsync(
                dbCtx,
                playerId,
                [.. invitations.Select(x => x.GuildEntityId)],
                ct
            )
            .ConfigureAwait(false);

        return new GuildOverviewPageSnapshot
        {
            TotalEntries = total,
            Entries =
            [
                .. invitations
                    .Where(x => guilds.ContainsKey(x.GuildEntityId))
                    .Select(x => new GuildOverviewEntrySnapshot
                    {
                        Guild = guilds[x.GuildEntityId].Overview,
                        InvitationId = x.Id,
                        InviterId = PlayerId.Parse(x.InviterId),
                        InviterName = x.InviterName,
                    }),
            ],
        };
    }

    private async Task<GuildOverviewPageSnapshot> GetTrendingAsync(
        PlayerId playerId,
        PageRequest page,
        CancellationToken ct
    )
    {
        var trends = await _grainFactory
            .GetGuildDirectoryGrain()
            .GetTrendingAsync(ct)
            .ConfigureAwait(false);
        var found = trends.Where(x => page.Matches(x.Name)).ToList();
        var shown = found.Skip(page.Skip).Take(page.Take).ToList();

        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var guilds = await LoadAsync(dbCtx, playerId, [.. shown.Select(x => x.GuildId.Value)], ct)
            .ConfigureAwait(false);

        return new GuildOverviewPageSnapshot
        {
            TotalEntries = found.Count,
            Entries =
            [
                .. shown
                    .Where(x => guilds.ContainsKey(x.GuildId.Value))
                    .Select(x => new GuildOverviewEntrySnapshot
                    {
                        Guild = guilds[x.GuildId.Value].Overview,
                        Score = x.RecentJoins,
                    }),
            ],
        };
    }

    /// <summary>The hotel's latest groups, the latest first; none of the private ones.</summary>
    private async Task<GuildOverviewPageSnapshot> GetNewAsync(
        PlayerId playerId,
        PageRequest page,
        CancellationToken ct
    )
    {
        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var latest = await dbCtx
            .Guilds.AsNoTracking()
            .Where(x => x.GuildType != GuildType.Private)
            .OrderByDescending(x => x.Id)
            .Take(_guildConfig.DiscoverListMax)
            .Select(x => new { x.Id, x.Name })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var found = latest.Where(x => page.Matches(x.Name)).Select(x => x.Id).ToList();
        var shown = found.Skip(page.Skip).Take(page.Take).ToList();
        var guilds = await LoadAsync(dbCtx, playerId, shown, ct).ConfigureAwait(false);

        return new GuildOverviewPageSnapshot
        {
            TotalEntries = found.Count,
            Entries =
            [
                .. shown
                    .Where(guilds.ContainsKey)
                    .Select(id => new GuildOverviewEntrySnapshot
                    {
                        Guild = guilds[id].Overview,
                        CreatedAt = guilds[id].CreatedAt,
                    }),
            ],
        };
    }

    /// <summary>These groups as the player sees them, by id.</summary>
    private static async Task<
        Dictionary<int, (GuildOverviewSnapshot Overview, DateTime CreatedAt)>
    > LoadAsync(TurboDbContext dbCtx, PlayerId playerId, List<int> guildIds, CancellationToken ct)
    {
        if (guildIds.Count == 0)
            return [];

        var memberRanks = GuildMemberRanks.MemberRanks();
        var guilds = await dbCtx
            .Guilds.AsNoTracking()
            .Where(x => guildIds.Contains(x.Id))
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var members = await dbCtx
            .GuildMembers.AsNoTracking()
            .Where(x => guildIds.Contains(x.GuildEntityId) && memberRanks.Contains(x.Rank))
            .GroupBy(x => x.GuildEntityId)
            .Select(g => new { GuildId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.GuildId, x => x.Count, ct)
            .ConfigureAwait(false);
        var ranks = await dbCtx
            .GuildMembers.AsNoTracking()
            .Where(x => x.PlayerEntityId == playerId.Value && guildIds.Contains(x.GuildEntityId))
            .ToDictionaryAsync(x => x.GuildEntityId, x => x.Rank, ct)
            .ConfigureAwait(false);

        return guilds.ToDictionary(
            x => x.Id,
            x =>
                (
                    x.ToOverviewSnapshot(
                        members.GetValueOrDefault(x.Id),
                        ranks.TryGetValue(x.Id, out var rank) ? rank : null
                    ),
                    x.CreatedAt
                )
        );
    }

    /// <summary>The rows asked for, and what their groups' names must contain.</summary>
    private readonly record struct PageRequest(int Skip, int Take, string Query)
    {
        public bool Matches(string name) =>
            name.Contains(Query, StringComparison.OrdinalIgnoreCase);
    }
}
