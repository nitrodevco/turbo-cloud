using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.Guilds;
using Turbo.Database.Extensions;
using Turbo.Guilds.Configuration;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Grains;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;

namespace Turbo.Guilds.Grains;

/// <summary>
/// One player's open group invitations. The rows are the only copy: every answer is a query and
/// every change is written at once, so there is nothing to load or flush. Being one grain per
/// invited player is what keeps two admins inviting at the same moment from both being let in.
///
/// It awaits the messengers (interleaved reads of their memory only), the settings, the player
/// directory and the presence it sends through. It never asks a group: groups await this grain.
/// </summary>
internal sealed class PlayerGuildInvitationGrain : Grain, IPlayerGuildInvitationGrain
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly GuildConfig _guildConfig;
    private readonly IGrainFactory _grainFactory;
    private readonly TimeProvider _timeProvider;

    private readonly PlayerGuildInvitationLiveState _state;

    private PlayerId PlayerId => _state.PlayerId;

    public PlayerGuildInvitationGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<GuildConfig> guildConfig,
        IGrainFactory grainFactory,
        TimeProvider timeProvider
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _guildConfig = guildConfig.Value;
        _grainFactory = grainFactory;
        _timeProvider = timeProvider;

        _state = new() { PlayerId = this.GetPlayerId() };
    }

    public async Task<GuildInvitationResultType> AddAsync(
        GuildInvitationRequestSnapshot request,
        CancellationToken ct
    )
    {
        var byWired = request.Source == GuildInvitationSourceType.Wired;

        if (!byWired && await RefusalOfAsync(request, ct) is { } refusal)
            return refusal;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var invitedTo = await Mine(dbCtx).Select(x => x.GuildEntityId).ToListAsync(ct);

        if (invitedTo.Contains(request.Guild.GuildId.Value))
            return GuildInvitationResultType.AlreadyInvited;

        if (invitedTo.Count >= _guildConfig.OpenInvitationsMax)
            return GuildInvitationResultType.TooManyInvitations;

        if (
            byWired
            && !TryCount(
                _state.InvitedByWiredAt,
                _guildConfig.WiredInvitationsMaxPerMinute,
                TimeSpan.FromMinutes(1)
            )
        )
            return GuildInvitationResultType.TooManyInvitations;

        var entity = new GuildInvitationEntity
        {
            GuildEntityId = request.Guild.GuildId.Value,
            PlayerEntityId = PlayerId.Value,
            InviterEntityId = byWired ? null : request.InviterId.Value,
        };

        dbCtx.GuildInvitations.Add(entity);
        await dbCtx.SaveChangesAsync(ct);

        await _grainFactory.SendComposerToPlayerAsync(
            PlayerId,
            new GroupInvitationUpdateMessageComposer
            {
                ChangeType = GuildInvitationChangeType.Added,
                InvitationId = entity.Id,
                GuildId = request.Guild.GuildId,
                PendingCount = invitedTo.Count + 1,
                RoomId = request.RoomId,
                Guild = request.Guild,
                InviterId = byWired ? PlayerId.Parse(0) : request.InviterId,
                InviterName = byWired
                    ? string.Empty
                    : await _grainFactory
                        .GetPlayerDirectoryGrain()
                        .GetPlayerNameAsync(request.InviterId, ct),
            },
            ct
        );

        return GuildInvitationResultType.Success;
    }

    /// <summary>
    /// Why this player does not take an invitation from that one, or null when they do. Blocks
    /// count wherever it comes from; friendship and the settings only from the friends window
    /// ("You can always be invited to a group room you're currently in",
    /// <c>groups.settings.exception</c>).
    /// </summary>
    private async Task<GuildInvitationResultType?> RefusalOfAsync(
        GuildInvitationRequestSnapshot request,
        CancellationToken ct
    )
    {
        var messenger = _grainFactory.GetPlayerMessengerGrain(PlayerId);
        var blockingTask = messenger.IsBlockingAsync(request.InviterId, ct);
        var blockedTask = _grainFactory
            .GetPlayerMessengerGrain(request.InviterId)
            .IsBlockingAsync(PlayerId, ct);

        await Task.WhenAll(blockingTask, blockedTask);

        if (await blockingTask || await blockedTask)
            return GuildInvitationResultType.BlockedByUser;

        if (request.Source != GuildInvitationSourceType.FriendsWindow)
            return null;

        var relation = await messenger.GetProfileRelationAsync(request.InviterId, ct);

        if (!relation.IsFriend)
            return GuildInvitationResultType.NotAFriend;

        var settings = await _grainFactory.GetPlayerSettingsGrain(PlayerId).GetSettingsAsync(ct);
        var allowed = settings.GroupInvitationMode switch
        {
            GuildInvitationModeType.Friends => true,
            GuildInvitationModeType.RelationshipStatus => relation.HasRelationshipStatus,
            _ => false,
        };

        return allowed ? null : GuildInvitationResultType.RefusedBySettings;
    }

    public async Task<GuildInvitationSnapshot?> GetAsync(int invitationId, CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entity = await Mine(dbCtx)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == invitationId, ct);

        return entity?.ToSnapshot();
    }

    public async Task<int> GetCountAsync(CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        return await Mine(dbCtx).CountAsync(ct);
    }

    public async Task SendCountAsync(CancellationToken ct) =>
        await _grainFactory.SendComposerToPlayerAsync(
            PlayerId,
            new GroupInvitationCountMessageComposer { PendingCount = await GetCountAsync(ct) },
            ct
        );

    public Task<bool> RemoveAsync(int invitationId, CancellationToken ct) =>
        RemoveWhereAsync(x => x.Id == invitationId, ct);

    public Task<bool> RemoveForGuildAsync(GuildId guildId, CancellationToken ct)
    {
        var id = guildId.Value;

        return RemoveWhereAsync(x => x.GuildEntityId == id, ct);
    }

    public Task RemoveFromInviterAsync(PlayerId inviterId, CancellationToken ct)
    {
        var id = inviterId.Value;

        return RemoveWhereAsync(x => x.InviterEntityId == id, ct);
    }

    public async Task RemoveAllAsync(CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        await Mine(dbCtx).ExecuteDeleteAsync(ct);
    }

    public async Task OnGuildDeletedAsync(
        GuildId guildId,
        int invitationId,
        CancellationToken ct
    ) => await SendRemovedAsync([(invitationId, guildId)], await GetCountAsync(ct), ct);

    public Task<bool> TryCountSentAsync(CancellationToken ct) =>
        Task.FromResult(
            TryCount(
                _state.SentAt,
                _guildConfig.InvitationsMaxPerWindow,
                TimeSpan.FromMilliseconds(_guildConfig.InvitationSendWindowMs)
            )
        );

    /// <summary>Counts one more now, unless <paramref name="max"/> were counted within the window.</summary>
    private bool TryCount(Queue<DateTime> countedAt, int max, TimeSpan window)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        while (countedAt.TryPeek(out var oldest) && now - oldest >= window)
            countedAt.Dequeue();

        if (countedAt.Count >= max)
            return false;

        countedAt.Enqueue(now);

        return true;
    }

    private async Task<bool> RemoveWhereAsync(
        Expression<Func<GuildInvitationEntity, bool>> predicate,
        CancellationToken ct
    )
    {
        List<GuildInvitationEntity> removed;
        int left;

        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        {
            removed = await Mine(dbCtx).AsNoTracking().Where(predicate).ToListAsync(ct);

            if (removed.Count == 0)
                return false;

            // Not tracked removes: a group or an inviter deleted meanwhile took the row along.
            await Mine(dbCtx).Where(predicate).ExecuteDeleteAsync(ct);

            left = await Mine(dbCtx).CountAsync(ct);
        }

        await SendRemovedAsync(
            [.. removed.Select(x => (x.Id, GuildId.Parse(x.GuildEntityId)))],
            left,
            ct
        );

        return true;
    }

    private async Task SendRemovedAsync(
        List<(int InvitationId, GuildId GuildId)> removed,
        int left,
        CancellationToken ct
    )
    {
        foreach (var (invitationId, guildId) in removed)
            await _grainFactory.SendComposerToPlayerAsync(
                PlayerId,
                new GroupInvitationUpdateMessageComposer
                {
                    ChangeType = GuildInvitationChangeType.Removed,
                    InvitationId = invitationId,
                    GuildId = guildId,
                    PendingCount = left,
                },
                ct
            );
    }

    private IQueryable<GuildInvitationEntity> Mine(TurboDbContext dbCtx)
    {
        var playerId = PlayerId.Value;

        return dbCtx.GuildInvitations.Where(x => x.PlayerEntityId == playerId);
    }
}
