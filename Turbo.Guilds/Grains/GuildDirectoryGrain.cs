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
using Orleans.Runtime;
using Turbo.Database.Context;
using Turbo.Database.Entities.Guilds;
using Turbo.Database.Extensions;
using Turbo.Guilds.Configuration;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Grains;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;

namespace Turbo.Guilds.Grains;

/// <summary>
/// Every group in the hotel, one grain: name, badge, homeroom and owner. It is a read-through
/// cache over <c>guilds</c>, loaded on activation and again on a timer, with the group grains
/// telling it about their own changes in between. Nothing here is written back.
///
/// Every room activation asks it whether it is somebody's homeroom, and every badge drawn asks
/// it for a code, so its methods answer from memory and the only queries are the reload. Kept
/// alive because reactivating means reading every group again while all of those reads wait.
/// </summary>
[KeepAlive]
internal sealed class GuildDirectoryGrain : Grain, IGuildDirectoryGrain
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly GuildConfig _guildConfig;
    private readonly ILogger<IGuildDirectoryGrain> _logger;

    /// <summary>The middle cell of the 3x3 grid, where a base part belongs.</summary>
    private const int DEFAULT_BADGE_POSITION = 4;

    private readonly GuildDirectoryLiveState _state = new();

    private IDisposable? _refreshTimer;

    public GuildDirectoryGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<GuildConfig> guildConfig,
        ILogger<IGuildDirectoryGrain> logger
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _guildConfig = guildConfig.Value;
        _logger = logger;
    }

    public override async Task OnActivateAsync(CancellationToken ct)
    {
        try
        {
            await HydrateAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to hydrate the guild directory");

            throw;
        }

        // Interleaved, so the reads go on answering while the reload queries; see HydrateAsync.
        _refreshTimer = this.RegisterGrainTimer<object?>(
            static async (self, ct) => await ((GuildDirectoryGrain)self!).RefreshAsync(ct),
            this,
            new GrainTimerCreationOptions
            {
                DueTime = TimeSpan.FromMilliseconds(_guildConfig.DirectoryRefreshMs),
                Period = TimeSpan.FromMilliseconds(_guildConfig.DirectoryRefreshMs),
                Interleave = true,
            }
        );
    }

    public override Task OnDeactivateAsync(DeactivationReason reason, CancellationToken ct)
    {
        _refreshTimer?.Dispose();
        _refreshTimer = null;

        return Task.CompletedTask;
    }

    public Task<ImmutableArray<GuildSummarySnapshot>> GetSummariesAsync(
        ImmutableArray<GuildId> guildIds,
        CancellationToken ct
    ) =>
        Task.FromResult(
            guildIds
                .Select(guildId => _state.SummaryByGuildId.GetValueOrDefault(guildId.Value))
                .OfType<GuildSummarySnapshot>()
                .ToImmutableArray()
        );

    public Task<GuildSummarySnapshot?> GetSummaryAsync(GuildId guildId, CancellationToken ct) =>
        Task.FromResult(_state.SummaryByGuildId.GetValueOrDefault(guildId.Value));

    public Task<GuildSummarySnapshot?> GetGuildOfRoomAsync(RoomId roomId, CancellationToken ct) =>
        Task.FromResult(GuildOfRoom(roomId));

    public Task<ImmutableArray<GuildSummarySnapshot>> GetGuildsOfRoomsAsync(
        ImmutableArray<RoomId> roomIds,
        CancellationToken ct
    ) =>
        Task.FromResult(
            roomIds.Select(GuildOfRoom).OfType<GuildSummarySnapshot>().ToImmutableArray()
        );

    private GuildSummarySnapshot? GuildOfRoom(RoomId roomId) =>
        _state.GuildIdByRoomId.TryGetValue(roomId.Value, out var guildId)
            ? _state.SummaryByGuildId.GetValueOrDefault(guildId)
            : null;

    /// <summary>
    /// Ordered by member count, which the timer refreshes rather than the joins themselves. A
    /// listing of the hotel's biggest groups does not need to be to the minute, and paying a
    /// grain call per join to keep it so would not be worth it.
    /// </summary>
    public Task<ImmutableArray<RoomId>> GetGuildBaseRoomIdsAsync(CancellationToken ct) =>
        Task.FromResult(
            _state
                .SummaryByGuildId.Values.OrderByDescending(summary =>
                    _state.MemberCountByGuildId.GetValueOrDefault(summary.GuildId.Value)
                )
                .ThenByDescending(summary => summary.GuildId.Value)
                .Take(_guildConfig.GuildBaseSearchResultLimit)
                .Select(summary => summary.RoomId)
                .ToImmutableArray()
        );

    /// <summary>As of the last reload, like the member counts; a group deleted since is left out.</summary>
    public Task<ImmutableArray<GuildTrendSnapshot>> GetTrendingAsync(CancellationToken ct)
    {
        var trends = ImmutableArray.CreateBuilder<GuildTrendSnapshot>(_state.Trending.Count);

        foreach (var (guildId, recentJoins) in _state.Trending)
        {
            // Nobody can join a private group, so it is none to discover.
            if (
                _state.SummaryByGuildId.TryGetValue(guildId, out var summary)
                && summary.Type != GuildType.Private
            )
                trends.Add(
                    new GuildTrendSnapshot
                    {
                        GuildId = summary.GuildId,
                        Name = summary.Name,
                        RecentJoins = recentJoins,
                    }
                );
        }

        return Task.FromResult(trends.ToImmutable());
    }

    public Task<GuildEditorDataSnapshot> GetEditorDataAsync(CancellationToken ct) =>
        Task.FromResult(_state.EditorData);

    /// <summary>
    /// The badge the creation wizard opens on: <see cref="GuildConfig.DefaultBadgeLayers"/>, or
    /// the first base part in the first badge colour, centred, when that names no base this
    /// hotel has. Deterministic on purpose: the creator is about to open the editor on it, and a
    /// badge that differs every time the wizard is reopened is a badge they cannot get back.
    /// </summary>
    public Task<ImmutableArray<GuildBadgePartSnapshot>> GetDefaultBadgePartsAsync(
        CancellationToken ct
    )
    {
        var configured = ConfiguredBadgeParts();

        if (configured.Length > 0)
            return Task.FromResult(configured);

        var basePart = _state.EditorData.BaseParts.FirstOrDefault();
        var color = _state.EditorData.BadgeColors.FirstOrDefault();

        return Task.FromResult<ImmutableArray<GuildBadgePartSnapshot>>(
            basePart is null || color is null
                ? []
                :
                [
                    new GuildBadgePartSnapshot
                    {
                        Type = GuildBadgePartType.Base,
                        PartId = basePart.PartId,
                        ColorId = color.ColorId,
                        Position = DEFAULT_BADGE_POSITION,
                    },
                ]
        );
    }

    /// <summary>
    /// The configured default layers that this hotel's parts and colours can draw, or none when
    /// the list is malformed or its base is not one of them.
    /// </summary>
    private ImmutableArray<GuildBadgePartSnapshot> ConfiguredBadgeParts()
    {
        var numbers = new List<int>();

        foreach (var token in _guildConfig.DefaultBadgeLayers.Split(','))
        {
            if (!int.TryParse(token.Trim(), out var number))
                return [];

            numbers.Add(number);
        }

        if (numbers.Count == 0 || numbers.Count % 3 != 0)
            return [];

        var editor = _state.EditorData;
        var parts = ImmutableArray.CreateBuilder<GuildBadgePartSnapshot>();

        for (var i = 0; i < numbers.Count; i += 3)
        {
            var type = i == 0 ? GuildBadgePartType.Base : GuildBadgePartType.Symbol;
            var known = type == GuildBadgePartType.Base ? editor.BaseParts : editor.SymbolParts;
            var drawable =
                numbers[i] > 0
                && known.Any(part => part.PartId == numbers[i])
                && editor.BadgeColors.Any(color => color.ColorId == numbers[i + 1])
                && numbers[i + 2] is >= 0 and <= GuildBadgeCodes.POSITION_MAX;

            if (type == GuildBadgePartType.Base && !drawable)
                return [];

            parts.Add(
                new GuildBadgePartSnapshot
                {
                    Type = type,
                    PartId = drawable ? numbers[i] : 0,
                    ColorId = drawable ? numbers[i + 1] : 0,
                    Position = drawable ? numbers[i + 2] : 0,
                }
            );
        }

        return parts.ToImmutable();
    }

    public Task<ImmutableArray<GuildSummarySnapshot>> SearchByNameAsync(
        string query,
        CancellationToken ct
    ) =>
        Task.FromResult(
            string.IsNullOrWhiteSpace(query)
                ? []
                : _state
                    .SummaryByGuildId.Values.Where(summary =>
                        summary.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    )
                    .OrderByDescending(summary =>
                        _state.MemberCountByGuildId.GetValueOrDefault(summary.GuildId.Value)
                    )
                    .Take(_guildConfig.NameSearchResultLimit)
                    .ToImmutableArray()
        );

    public Task OnGuildChangedAsync(GuildSummarySnapshot summary, CancellationToken ct)
    {
        ApplyChanged(summary);

        _state.ChangesDuringReload?.Add((summary.GuildId.Value, summary));

        return Task.CompletedTask;
    }

    public Task OnGuildRemovedAsync(GuildId guildId, CancellationToken ct)
    {
        ApplyRemoved(guildId);

        _state.ChangesDuringReload?.Add((guildId.Value, null));

        return Task.CompletedTask;
    }

    private void ApplyChanged(GuildSummarySnapshot summary)
    {
        // A group that moved rooms or changed hands would otherwise leave its old keys behind.
        // Neither is possible today, and this is what keeps that from being load-bearing.
        Forget(summary.GuildId);

        _state.SummaryByGuildId[summary.GuildId.Value] = summary;
        _state.GuildIdByRoomId[summary.RoomId.Value] = summary.GuildId.Value;
        _state.OwnedCountByPlayerId[summary.OwnerId.Value] =
            _state.OwnedCountByPlayerId.GetValueOrDefault(summary.OwnerId.Value) + 1;
    }

    private void ApplyRemoved(GuildId guildId)
    {
        Forget(guildId);

        _state.MemberCountByGuildId.Remove(guildId.Value);
    }

    public Task ReloadAsync(CancellationToken ct) => HydrateAsync(ct);

    public Task<int> GetOwnedCountAsync(PlayerId playerId, CancellationToken ct) =>
        Task.FromResult(_state.OwnedCountByPlayerId.GetValueOrDefault(playerId.Value));

    /// <summary>Drops every index entry for this group, leaving its member count alone.</summary>
    private void Forget(GuildId guildId)
    {
        if (!_state.SummaryByGuildId.Remove(guildId.Value, out var previous))
            return;

        _state.GuildIdByRoomId.Remove(previous.RoomId.Value);

        var owned = _state.OwnedCountByPlayerId.GetValueOrDefault(previous.OwnerId.Value) - 1;

        if (owned > 0)
            _state.OwnedCountByPlayerId[previous.OwnerId.Value] = owned;
        else
            _state.OwnedCountByPlayerId.Remove(previous.OwnerId.Value);
    }

    /// <summary>The timer's reload. A failure keeps what it had and tries again next time.</summary>
    private async Task RefreshAsync(CancellationToken ct)
    {
        try
        {
            await HydrateAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to reload the guild directory; keeping the previous copy");
        }
    }

    /// <summary>
    /// Reads every group, then replaces the whole copy in one synchronous stretch. The reload
    /// timer is interleaved, so the reads keep answering from the old copy while the queries
    /// run; whatever the group grains told meanwhile is replayed on top, since the queries may
    /// have read the rows before those changes.
    /// </summary>
    private async Task HydrateAsync(CancellationToken ct)
    {
        List<(int GuildId, GuildSummarySnapshot? Summary)> changes = [];

        _state.ChangesDuringReload = changes;

        List<GuildEntity> guilds;
        List<(int GuildEntityId, int Members)> memberCounts;
        List<(int GuildId, int RecentJoins)> trending;
        HashSet<int> forumGuildIds;
        GuildEditorDataSnapshot editorData;

        try
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

            guilds = await dbCtx.Guilds.AsNoTracking().ToListAsync(ct);
            forumGuildIds =
            [
                .. await dbCtx
                    .GuildForums.AsNoTracking()
                    .Select(x => x.GuildEntityId)
                    .ToListAsync(ct),
            ];
            memberCounts =
            [
                .. (
                    await dbCtx
                        .GuildMembers.AsNoTracking()
                        .Where(x => GuildMemberRanks.MemberRanks().Contains(x.Rank))
                        .GroupBy(x => x.GuildEntityId)
                        .Select(g => new { GuildEntityId = g.Key, Members = g.Count() })
                        .ToListAsync(ct)
                ).Select(x => (x.GuildEntityId, x.Members)),
            ];

            var since = DateTime.UtcNow.AddDays(-_guildConfig.TrendingDays);

            // The owner's own row is the group being made, not somebody joining it.
            trending =
            [
                .. (
                    await dbCtx
                        .GuildMembers.AsNoTracking()
                        .Where(x =>
                            x.CreatedAt >= since
                            && (x.Rank == GuildMemberRank.Member || x.Rank == GuildMemberRank.Admin)
                            && x.GuildEntity!.GuildType != GuildType.Private
                        )
                        .GroupBy(x => x.GuildEntityId)
                        .Select(g => new { GuildEntityId = g.Key, Joins = g.Count() })
                        .OrderByDescending(x => x.Joins)
                        .ThenByDescending(x => x.GuildEntityId)
                        .Take(_guildConfig.DiscoverListMax)
                        .ToListAsync(ct)
                ).Select(x => (x.GuildEntityId, x.Joins)),
            ];

            // The palette before the guilds: a guild row stores colour ids and the summary
            // carries the hex, so the mapping below needs it in hand.
            editorData = await ReadEditorDataAsync(dbCtx, ct);
        }
        finally
        {
            _state.ChangesDuringReload = null;
        }

        _state.Clear();
        _state.EditorData = editorData;
        _state.Trending = trending;

        foreach (var guild in guilds)
        {
            var summary = guild.ToSummarySnapshot(
                editorData,
                hasForum: forumGuildIds.Contains(guild.Id)
            );

            _state.SummaryByGuildId[guild.Id] = summary;
            _state.GuildIdByRoomId[guild.RoomEntityId] = guild.Id;
            _state.OwnedCountByPlayerId[guild.PlayerEntityId] =
                _state.OwnedCountByPlayerId.GetValueOrDefault(guild.PlayerEntityId) + 1;
        }

        foreach (var (guildId, members) in memberCounts)
            _state.MemberCountByGuildId[guildId] = members;

        foreach (var (guildId, summary) in changes)
        {
            if (summary is null)
                ApplyRemoved(GuildId.Parse(guildId));
            else
                ApplyChanged(summary);
        }
    }

    private static async Task<GuildEditorDataSnapshot> ReadEditorDataAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var parts = await dbCtx
            .GuildBadgeParts.AsNoTracking()
            .OrderBy(x => x.PartId)
            .ToListAsync(ct);
        var colors = await dbCtx.GuildColors.AsNoTracking().OrderBy(x => x.ColorId).ToListAsync(ct);

        return new GuildEditorDataSnapshot
        {
            BaseParts =
            [
                .. parts
                    .Where(x => x.PartType == GuildBadgePartType.Base)
                    .Select(x => x.ToSnapshot()),
            ],
            SymbolParts =
            [
                .. parts
                    .Where(x => x.PartType == GuildBadgePartType.Symbol)
                    .Select(x => x.ToSnapshot()),
            ],
            BadgeColors =
            [
                .. colors
                    .Where(x => x.Slot == GuildColorSlotType.Badge)
                    .Select(x => x.ToSnapshot()),
            ],
            PrimaryColors =
            [
                .. colors
                    .Where(x => x.Slot == GuildColorSlotType.Primary)
                    .Select(x => x.ToSnapshot()),
            ],
            SecondaryColors =
            [
                .. colors
                    .Where(x => x.Slot == GuildColorSlotType.Secondary)
                    .Select(x => x.ToSnapshot()),
            ],
        };
    }
}
