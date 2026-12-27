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
using Turbo.Players.Configuration;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.NameChange;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Players.NameChange;

/// <summary>
/// <see cref="IPlayerNameChangeService"/>. The rules are <c>Turbo:Players:NameChange</c>; the
/// standing is the <c>name.change</c> permission and Habbo Club, as the client checks it.
/// </summary>
public sealed class PlayerNameChangeService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<PlayerConfig> config,
    IGrainFactory grainFactory,
    IWordFilter wordFilter,
    IPlayerNamePolicy namePolicy,
    ILogger<PlayerNameChangeService> logger
) : IPlayerNameChangeService
{
    public async Task<PaidNameChangeOfferSnapshot?> GetOfferAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        var rules = config.Value.NameChange;

        if (!rules.Enabled)
            return null;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var changedAt = await db
            .Players.AsNoTracking()
            .Where(x => x.Id == playerId.Value)
            .Select(x => x.NameChangedAt)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        return new PaidNameChangeOfferSnapshot
        {
            CooldownDays = DaysLeft(changedAt, rules.CooldownDays, DateTime.UtcNow),
            ReservedNamesLimit = Math.Max(0, rules.ReservedNamesLimit),
            CreditsPrice = Math.Max(0, rules.CreditsPrice),
            ActivityPointsPrice = Math.Max(0, rules.ActivityPointsPrice),
            ActivityPointType = rules.ActivityPointType,
            Banned = !await grainFactory
                .HasPermissionAsync(playerId, PermissionNodes.NAME_CHANGE, ct)
                .ConfigureAwait(false),
        };
    }

    public async Task<ImmutableArray<ReservedNameSnapshot>> GetReservedNamesAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var names = await db
            .PlayerReservedNames.AsNoTracking()
            .Where(x => x.PlayerEntityId == playerId.Value)
            .OrderBy(x => x.Id)
            .Select(x => new ReservedNameSnapshot { Id = x.Id, Name = x.Name })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return [.. names];
    }

    public async Task<bool> MayChangeNowAsync(PlayerId playerId, CancellationToken ct) =>
        await StandingAsync(playerId, ct).ConfigureAwait(false) is null
        && await UnderReservedLimitAsync(playerId, ct).ConfigureAwait(false);

    public async Task<PaidNameChangeResultType> ChangeNameAsync(
        PlayerId playerId,
        string name,
        CancellationToken ct
    )
    {
        name = name?.Trim() ?? string.Empty;

        if (
            PlayerNames.Check(name) is not null
            || !PlayerNames.IsAllowedByHotel(name, namePolicy, wordFilter)
        )
            return PaidNameChangeResultType.InvalidName;

        if (await StandingAsync(playerId, ct).ConfigureAwait(false) is { } refused)
            return refused;

        var rules = config.Value.NameChange;
        List<WalletDebitRequest> cost = [];

        if (rules.CreditsPrice > 0)
            cost.Add(
                new WalletDebitRequest
                {
                    CurrencyKind = CurrencyKind.Credits,
                    Amount = rules.CreditsPrice,
                }
            );

        if (rules.ActivityPointsPrice > 0)
            cost.Add(
                new WalletDebitRequest
                {
                    CurrencyKind = CurrencyKind.ActivityPoints(rules.ActivityPointType),
                    Amount = rules.ActivityPointsPrice,
                }
            );

        var cause = MovementCause.New(MovementCauses.PLAYER_NAME_CHANGE, playerId.Value);

        var result = PaidNameChangeResultType.NotAllowed;
        var purchase = await grainFactory
            .BuyAsync(
                playerId,
                cost,
                cause,
                async goodsCause =>
                {
                    try
                    {
                        result = await grainFactory
                            .GetPlayerGrain(playerId)
                            .ChangeNameAsync(name, goodsCause, ct)
                            .ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogError(
                            ex,
                            "Failed to change the name of player {PlayerId} to {PlayerName}",
                            playerId,
                            name
                        );
                    }

                    return result == PaidNameChangeResultType.Success ? name : null;
                },
                logger,
                ct
            )
            .ConfigureAwait(false);

        // The name may be changed though the answer was lost.
        return purchase.IsBought ? PaidNameChangeResultType.Success : result;
    }

    public async Task<ImmutableArray<ReservedNameSnapshot>> ReleaseReservedNameAsync(
        PlayerId playerId,
        int reservedNameId,
        CancellationToken ct
    )
    {
        await grainFactory
            .GetPlayerGrain(playerId)
            .ReleaseReservedNameAsync(reservedNameId, ct)
            .ConfigureAwait(false);

        return await GetReservedNamesAsync(playerId, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// What refuses the player a change before the name is looked at, in the order the client
    /// says it: off, banned, the wait, no Habbo Club. Null when nothing does.
    /// </summary>
    private async Task<PaidNameChangeResultType?> StandingAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        var offer = await GetOfferAsync(playerId, ct).ConfigureAwait(false);

        if (offer is null)
            return PaidNameChangeResultType.NotAllowed;

        if (offer.Banned)
            return PaidNameChangeResultType.Banned;

        if (offer.CooldownDays > 0)
            return PaidNameChangeResultType.NotAllowed;

        return await grainFactory.HasActiveClubAsync(playerId, ct).ConfigureAwait(false)
            ? null
            : PaidNameChangeResultType.NoClub;
    }

    /// <summary>Whether the player keeps fewer reserved names than the limit; the client refuses a change at it.</summary>
    private async Task<bool> UnderReservedLimitAsync(PlayerId playerId, CancellationToken ct)
    {
        var limit = config.Value.NameChange.ReservedNamesLimit;

        if (limit <= 0)
            return true;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
                .PlayerReservedNames.AsNoTracking()
                .CountAsync(x => x.PlayerEntityId == playerId.Value, ct)
                .ConfigureAwait(false) < limit;
    }

    /// <summary>Whole days, rounded up, until <paramref name="changedAt"/> is a wait ago; 0 once it is.</summary>
    private static int DaysLeft(DateTime? changedAt, int cooldownDays, DateTime now)
    {
        if (changedAt is null || cooldownDays <= 0)
            return 0;

        var left = changedAt.Value.AddDays(cooldownDays) - now;

        return left > TimeSpan.Zero ? (int)Math.Ceiling(left.TotalDays) : 0;
    }
}
