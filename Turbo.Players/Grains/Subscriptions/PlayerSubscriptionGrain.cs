using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Achievements;
using Turbo.Database.Context;
using Turbo.Database.Entities.Players;
using Turbo.Database.Extensions;
using Turbo.Players.Configuration;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Messages.Outgoing.Catalog;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Grains.Subscriptions;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Players.Grains.Subscriptions;

/// <summary>
/// Owns a player's subscriptions. Write-through: an extension is saved before the in-memory row
/// moves, so an activation can be collected at any time without a flush on deactivation.
/// </summary>
internal sealed partial class PlayerSubscriptionGrain : Grain, IPlayerSubscriptionGrain
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly SubscriptionConfig _subscriptionConfig;
    private readonly IGrainFactory _grainFactory;
    private readonly ILogger<IPlayerSubscriptionGrain> _logger;
    private readonly IAchievementFactRecorder _achievementFacts;
    private readonly TimeProvider _time;

    private readonly PlayerSubscriptionLiveState _state;

    private PlayerId PlayerId => _state.PlayerId;

    public PlayerSubscriptionGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<PlayerConfig> playerConfig,
        IGrainFactory grainFactory,
        IAchievementFactRecorder achievementFacts,
        TimeProvider time,
        ILogger<IPlayerSubscriptionGrain> logger
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _subscriptionConfig = playerConfig.Value.Subscriptions;
        _grainFactory = grainFactory;
        _logger = logger;
        _achievementFacts = achievementFacts;
        _time = time;

        _state = new() { PlayerId = this.GetPlayerId() };
    }

    public override async Task OnActivateAsync(CancellationToken ct)
    {
        try
        {
            await HydrateAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to hydrate the subscriptions of player {PlayerId}",
                PlayerId
            );

            throw;
        }
    }

    public Task<PlayerSubscriptionSnapshot> GetAsync(
        SubscriptionType subscriptionType,
        CancellationToken ct
    ) => SnapshotAsync(subscriptionType, ct);

    public async Task<bool> HasActiveAsync(
        SubscriptionType subscriptionType,
        CancellationToken ct
    ) => (await SnapshotAsync(subscriptionType, ct)).IsActive;

    public Task OnChangedAsync(SubscriptionType subscriptionType, CancellationToken ct) =>
        NotifyChangedAsync(subscriptionType, ct);

    public Task ExtendAsync(SubscriptionType subscriptionType, int days, CancellationToken ct) =>
        ExtendCoreAsync(subscriptionType, days, null, ct);

    public Task ExtendPurchasedAsync(
        SubscriptionType subscriptionType,
        int days,
        MovementCause cause,
        CancellationToken ct
    ) => ExtendCoreAsync(subscriptionType, days, cause, ct);

    /// <param name="purchase">What paid for the days, closed by the save that adds them; null for days that are given.</param>
    private async Task ExtendCoreAsync(
        SubscriptionType subscriptionType,
        int days,
        MovementCause? purchase,
        CancellationToken ct
    )
    {
        if (days <= 0)
        {
            _logger.LogWarning(
                "Refused to extend the {SubscriptionType} of player {PlayerId} by {Days} days",
                subscriptionType,
                PlayerId,
                days
            );

            return;
        }

        var now = DateTime.UtcNow;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entity = await dbCtx.PlayerSubscriptions.FirstOrDefaultAsync(
            x => x.PlayerEntityId == PlayerId.Value && x.SubscriptionType == subscriptionType,
            ct
        );

        if (entity is null)
        {
            entity = new PlayerSubscriptionEntity
            {
                PlayerEntityId = PlayerId.Value,
                SubscriptionType = subscriptionType,
            };

            dbCtx.PlayerSubscriptions.Add(entity);
        }

        var joining = entity.FirstSubscribedAt is null;

        entity.FirstSubscribedAt ??= now;

        // A membership that is still running is extended from its end, a lapsed one from now.
        // ClubOfferSnapshot.ForSubscription shows the buyer the date this works out to, so the
        // two have to agree.
        var from = entity.ExpiresAt is { } end && end > now ? end : now;

        if (from == now)
            entity.RunStartedAt = now;

        entity.ExpiresAt = from.AddDays(days);
        entity.TotalDaysSubscribed += days;
        if (purchase is not null)
        {
            entity.PurchasedDaysSubscribed += days;
            dbCtx.HandOverPaid(purchase);
        }

        entity.PeriodsPurchased++;

        if (subscriptionType == SubscriptionType.BuildersClub)
            entity.FurniLimit = NextFurniLimit(entity.FurniLimit, joining);

        if (subscriptionType == SubscriptionType.HabboClub)
        {
            // Duration is reconciled from the subscription row; the journal wakes offline recovery after committed extensions.
            _achievementFacts.Record(
                dbCtx,
                PlayerId,
                new()
                {
                    Source = AchievementSources.HC,
                    Amount = 0,
                    OperationId = Guid.NewGuid().ToString("N"),
                    OccurredAtUtc = now,
                }
            );
        }
        await dbCtx.SaveChangesAsync(ct);

        _state.SubscriptionsByType[subscriptionType] = entity;

        _logger.LogInformation(
            "Player {PlayerId} holds {SubscriptionType} until {ExpiresAt} after {Days} days were added",
            PlayerId,
            subscriptionType,
            entity.ExpiresAt,
            days
        );

        await AnnounceSavedAsync(subscriptionType, ct);
    }

    public Task<bool> RaiseFurniLimitAsync(int furni, CancellationToken ct) =>
        RaiseFurniLimitCoreAsync(furni, null, ct);

    public Task<bool> RaisePurchasedFurniLimitAsync(
        int furni,
        MovementCause cause,
        CancellationToken ct
    ) => RaiseFurniLimitCoreAsync(furni, cause, ct);

    private async Task<bool> RaiseFurniLimitCoreAsync(
        int furni,
        MovementCause? purchase,
        CancellationToken ct
    )
    {
        var builders = await SnapshotAsync(SubscriptionType.BuildersClub, ct);
        var held = _state.SubscriptionsByType.GetValueOrDefault(SubscriptionType.BuildersClub);

        // What somebody who never joined may borrow is the hotel's trial, not a limit of theirs.
        var current = builders.HasEverBeenMember ? builders.FurniLimit : held?.FurniLimit ?? 0;
        var raised = (long)current + furni;

        if (furni <= 0 || raised > _subscriptionConfig.BuildersClubMaxFurniLimit)
        {
            _logger.LogWarning(
                "Refused to raise the Builders Club furni limit of player {PlayerId} from {FurniLimit} by {Furni}",
                PlayerId,
                current,
                furni
            );

            return false;
        }

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entity = await dbCtx.PlayerSubscriptions.FirstOrDefaultAsync(
            x =>
                x.PlayerEntityId == PlayerId.Value
                && x.SubscriptionType == SubscriptionType.BuildersClub,
            ct
        );

        if (entity is null)
        {
            entity = new PlayerSubscriptionEntity
            {
                PlayerEntityId = PlayerId.Value,
                SubscriptionType = SubscriptionType.BuildersClub,
            };

            dbCtx.PlayerSubscriptions.Add(entity);
        }

        entity.FurniLimit = (int)raised;

        if (purchase is not null)
            dbCtx.HandOverPaid(purchase);

        await dbCtx.SaveChangesAsync(ct);

        _state.SubscriptionsByType[SubscriptionType.BuildersClub] = entity;

        _logger.LogInformation(
            "Player {PlayerId} may borrow {FurniLimit} Builders Club furni after {Furni} were added",
            PlayerId,
            entity.FurniLimit,
            furni
        );

        await AnnounceSavedAsync(SubscriptionType.BuildersClub, ct);

        return true;
    }

    /// <summary>
    /// Tells of a change that is saved. A failure here is logged and not thrown: the caller would
    /// take it for days that were never given, and refund them or give the present back.
    /// </summary>
    private async Task AnnounceSavedAsync(SubscriptionType subscriptionType, CancellationToken ct)
    {
        try
        {
            await NotifyChangedAsync(subscriptionType, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to tell of the changed {SubscriptionType} of player {PlayerId}",
                subscriptionType,
                PlayerId
            );
        }
    }

    /// <summary>
    /// Tells the client, the rights it is sent, the room the player stands in and the Builders
    /// Club rooms that a membership changed, whether bought or granted by permission.
    /// </summary>
    private async Task NotifyChangedAsync(SubscriptionType subscriptionType, CancellationToken ct)
    {
        if (subscriptionType == SubscriptionType.HabboClub)
        {
            var club = await SnapshotAsync(SubscriptionType.HabboClub, ct);

            // Not awaited: the permission grain and the catalog both read the club back from
            // this grain, which they could not do while this call waited on them.
            AnnounceClubChangedAsync(ct)
                .LogAndForget(
                    _logger,
                    "tell player {PlayerId} about their Habbo Club change",
                    PlayerId
                );

            // The room this player is standing in keeps the new expiry against their avatar for
            // the wired @is_hc variable. Not awaited: the presence has a room to tell and this
            // grain has nothing to do with what it says.
            _grainFactory
                .GetPlayerPresenceGrain(PlayerId)
                .OnHabboClubChangedAsync(club.ExpiresAt, ct)
                .LogAndForget(
                    _logger,
                    "tell the room of player {PlayerId} about their Habbo Club",
                    PlayerId
                );
        }

        if (subscriptionType == SubscriptionType.BuildersClub)
        {
            await SendStatusAsync(ct);

            // Rooms hidden while this membership was lapsed can come back. Not awaited: the
            // club has rooms of its own to talk to and this grain has nothing to do with them.
            _grainFactory
                .GetBuildersClubGrain()
                .OnSubscriptionChangedAsync(PlayerId, ct)
                .LogAndForget(
                    _logger,
                    "refresh the Builders Club rooms of player {PlayerId}",
                    PlayerId
                );
        }
    }

    /// <summary>
    /// What Habbo sends the moment a Habbo Club membership starts, in one go and in this order
    /// (official client capture of the 31 days HC box): <c>UserRights</c> with the new club level,
    /// <c>ScrSendUserInfo</c> as a subscription change, and <c>ClubGiftNotification</c> when club
    /// gifts are waiting - the same notice that follows every <c>ScrSendUserInfo</c> of a member.
    /// No Builders Club status: that membership did not change.
    /// </summary>
    private async Task AnnounceClubChangedAsync(CancellationToken ct)
    {
        await _grainFactory.GetPlayerPermissionGrain(PlayerId).SendClubLevelAsync(ct);

        await SendClubInfoAsync(ScrUserInfoResponseType.SubscriptionChanged, ct);

        var gifts = await _grainFactory.GetCatalogPurchaseGrain(PlayerId).GetClubGiftInfoAsync(ct);

        if (gifts is { GiftsAvailable: > 0 })
            await _grainFactory.SendComposerToPlayerAsync(
                PlayerId,
                new ClubGiftNotificationEventMessageComposer { NumGifts = gifts.GiftsAvailable },
                ct
            );
    }

    public async Task SendStatusAsync(CancellationToken ct)
    {
        var builders = await SnapshotAsync(SubscriptionType.BuildersClub, ct);

        await _grainFactory.SendComposerToPlayerAsync(
            PlayerId,
            new BuildersClubSubscriptionStatusMessageComposer
            {
                SecondsLeft = builders.SecondsLeft,
                FurniLimit = builders.FurniLimit,
                MaxFurniLimit = builders.MaxFurniLimit,
                SecondsLeftWithGrace = builders.SecondsLeftWithGrace,
            },
            ct
        );
    }

    public async Task SendClubInfoAsync(ScrUserInfoResponseType responseType, CancellationToken ct)
    {
        var club = await SnapshotAsync(SubscriptionType.HabboClub, ct);
        var daysPerPeriod = Math.Max(1, _subscriptionConfig.DaysPerPeriod);
        // The client adds these two back up as periods * 31 + days (ClubBuyCatalogWidget), so
        // they are a split of the same total, and the period being served is not one ahead:
        // a fresh 31 days reads as 31 days and no periods ahead (official client capture of
        // the 31 days HC box), so the days run 1..31 while a membership lasts.
        var periodsAhead = club.DaysRemaining > 0 ? (club.DaysRemaining - 1) / daysPerPeriod : 0;

        await _grainFactory.SendComposerToPlayerAsync(
            PlayerId,
            new ScrSendUserInfoMessageComposer
            {
                ProductName = _subscriptionConfig.HabboClubProductName,
                DaysToPeriodEnd = club.DaysRemaining - periodsAhead * daysPerPeriod,
                PeriodsSubscribedAhead = periodsAhead,
                // Periods already served: the same capture reads 18 for 566 past days with the
                // new 31 days not counted.
                MemberPeriods = club.DaysConsumed / daysPerPeriod,
                ResponseType = responseType,
                HasEverBeenMember = club.HasEverBeenMember,
                // The client gates group creation on this (HabboGroupsManager), and treats club
                // and VIP as one level, so an active membership is a VIP one.
                IsVIP = club.IsActive,
                PastClubDays = club.DaysConsumed,
                // Nothing grants citizenship VIP, which is the only thing this counts.
                PastVipDays = 0,
                MinutesUntilExpiration = club.MinutesUntilExpiration,
                MinutesSinceLastModified = club.MinutesSinceLastModified,
            },
            ct
        );
    }

    /// <summary>
    /// What a purchase raises the borrow limit to: the base on the first one, over any upgrade
    /// opened before joining, and a step on each one after, never past the hotel's ceiling.
    /// </summary>
    private int NextFurniLimit(int current, bool joining) =>
        Math.Min(
            _subscriptionConfig.BuildersClubMaxFurniLimit,
            joining || current <= 0
                ? current + _subscriptionConfig.BuildersClubBaseFurniLimit
                : current + _subscriptionConfig.BuildersClubFurniLimitPerExtension
        );

    /// <summary>
    /// The subscription as it stands this instant, counting one held by permission. Asked
    /// interleaved: the permission grain reads the club level back from this one.
    /// </summary>
    private async Task<PlayerSubscriptionSnapshot> SnapshotAsync(
        SubscriptionType subscriptionType,
        CancellationToken ct
    )
    {
        var node = subscriptionType switch
        {
            SubscriptionType.HabboClub => PermissionNodes.Club.HABBO_CLUB_UNLIMITED,
            SubscriptionType.BuildersClub => PermissionNodes.Club.BUILDERS_CLUB_UNLIMITED,
            _ => null,
        };
        if (node is null)
            return BuildSnapshot(subscriptionType, null);

        var grant = await _grainFactory
            .GetPlayerPermissionGrain(PlayerId)
            .ExplainInterleavedAsync(node, ct);

        return BuildSnapshot(
            subscriptionType,
            grant is { Granted: true } ? new PermissionGrant(grant.Decision?.GrantedUntil) : null
        );
    }

    /// <summary>A <c>club.*.unlimited</c> node held, and when it stops being held; null for ever.</summary>
    private sealed record PermissionGrant(DateTime? Until);

    /// <summary>
    /// The subscription as it stands this instant. A type the player has never bought is mapped
    /// from a row that was never written, so it reads as a lapsed one everywhere. One held by
    /// permission (<paramref name="grant"/>) runs until the node does, with a furni limit of its
    /// own, or longer if bought for longer; a permanent node shows a short time left that never
    /// comes closer (<see cref="SubscriptionConfig.PermanentHabboClubDisplayDays"/>). Nothing is
    /// written.
    /// </summary>
    private PlayerSubscriptionSnapshot BuildSnapshot(
        SubscriptionType subscriptionType,
        PermissionGrant? grant
    )
    {
        var unlimited = grant is not null;
        var now = DateTime.UtcNow;
        var entity = _state.SubscriptionsByType.GetValueOrDefault(subscriptionType);
        var row = entity
            ?? new PlayerSubscriptionEntity
            {
                PlayerEntityId = PlayerId.Value,
                SubscriptionType = subscriptionType,
            };

        if (unlimited)
        {
            var until = grant!.Until
                ?? (
                    subscriptionType == SubscriptionType.BuildersClub
                        ? now.AddHours(_subscriptionConfig.PermanentBuildersClubDisplayHours)
                        : now.AddDays(_subscriptionConfig.PermanentHabboClubDisplayDays)
                );

            row = new PlayerSubscriptionEntity
            {
                PlayerEntityId = row.PlayerEntityId,
                SubscriptionType = subscriptionType,
                FirstSubscribedAt = row.FirstSubscribedAt ?? now,
                RunStartedAt = row.RunStartedAt ?? row.FirstSubscribedAt ?? now,
                ExpiresAt = row.ExpiresAt is { } bought && bought > until ? bought : until,
                TotalDaysSubscribed = row.TotalDaysSubscribed,
                PurchasedDaysSubscribed = row.PurchasedDaysSubscribed,
                PeriodsPurchased = row.PeriodsPurchased,
                FurniLimit = Math.Max(
                    row.FurniLimit,
                    Math.Min(
                        _subscriptionConfig.PermanentBuildersClubFurniLimit,
                        _subscriptionConfig.BuildersClubMaxFurniLimit
                    )
                ),
                UpdatedAt = row.UpdatedAt,
            };
        }

        var snapshot = row.ToSnapshot(
            now,
            _subscriptionConfig.GraceDays,
            _subscriptionConfig.BuildersClubMaxFurniLimit
        );

        // Someone who has never subscribed still gets to try the Builders Club, up to the
        // handful of items the hotel lends a trial member; an upgrade opened before joining waits
        // on their row until they do.
        if (
            !unlimited
            && entity?.FirstSubscribedAt is null
            && subscriptionType == SubscriptionType.BuildersClub
        )
            return snapshot with { FurniLimit = _subscriptionConfig.BuildersClubTrialFurniLimit };

        return snapshot;
    }

    private async Task HydrateAsync(CancellationToken ct)
    {
        _state.SubscriptionsByType.Clear();

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entities = await dbCtx
            .PlayerSubscriptions.AsNoTracking()
            .Where(x => x.PlayerEntityId == PlayerId.Value)
            .ToListAsync(ct);

        foreach (var entity in entities)
            _state.SubscriptionsByType[entity.SubscriptionType] = entity;
    }
}
