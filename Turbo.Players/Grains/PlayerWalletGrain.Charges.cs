using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Players;
using Turbo.Database.Extensions;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Players.Grains;

internal sealed partial class PlayerWalletGrain
{
    public async Task<WalletDebitResult> ChargeAsync(
        List<WalletDebitRequest> price,
        ImmutableArray<OwedPart> owed,
        MovementCause cause,
        CancellationToken ct
    )
    {
        if (!TryNormalizeRequests(price, out var taken) || taken.Count == 0)
            return WalletDebitResult.Success();

        var now = DateTime.UtcNow;
        var charge = new OpenChargeEntity
        {
            OperationId = cause.OperationId,
            PlayerEntityId = PlayerId.Value,
            Cause = cause.Cause,
            CauseRef = cause.CauseRef,
            Actor = cause.ActorPlayerId,
            FirstSeq = cause.FirstSeq,
            Price = JsonSerializer.Serialize(
                taken.Select(x => new WalletDebit
                {
                    CurrencyKind = x.CurrencyKind,
                    Amount = x.Amount,
                })
            ),
            Owed = owed.IsDefaultOrEmpty ? null : JsonSerializer.Serialize(owed),
            CreatedAt = now,
            AttemptedAt = now,
        };

        var result = await DebitOnceAsync(
            taken,
            DebitReceipt(OperationReceipt(cause)),
            cause,
            charge,
            ct
        );

        return result.Succeeded ? result with { ChargeOpened = true } : result;
    }

    public async Task<ChargeRefundResult> RefundChargeAsync(
        MovementCause cause,
        CancellationToken ct
    )
    {
        OpenChargeSnapshot? charge = null;
        var paidBack = new List<(CurrencyKind Kind, int Amount, PlayerCurrencyEntity Balance)>();
        var refund = cause.ForRefund();
        WalletCreditResult result;

        for (var attempt = 0; ; attempt++)
        {
            charge = null;
            paidBack.Clear();

            try
            {
                result = await ApplyOnceAsync(
                    OperationReceipt(refund),
                    async dbCtx =>
                    {
                        charge = await PayBackAsync(dbCtx, cause, refund, paidBack, ct);

                        return charge is not null;
                    },
                    ct
                );

                break;
            }
            // What it paid for was handed over between the look and the write: another look finds
            // the charge closed. MySQL says so with no row changed, MariaDB 11.6+ with an error.
            catch (Exception ex)
                when (attempt < 2
                    && (ex is DbUpdateConcurrencyException || ex.IsRetryableWriteConflict())
                )
            {
                await Task.Delay(TimeSpan.FromMilliseconds(25 * (attempt + 1)), ct);
            }
        }

        switch (result)
        {
            case WalletCreditResult.AlreadyApplied:
                return ChargeRefundResult.Refunded;
            case WalletCreditResult.Rejected:
                return ChargeRefundResult.NothingToRefund;
        }

        _logger.LogInformation(
            "Gave back what player {PlayerId} was charged for {Cause} {CauseRef} (operation {OperationId})",
            PlayerId,
            charge!.Cause.Cause,
            charge.Cause.CauseRef,
            cause.OperationId
        );

        foreach (var (kind, _, balance) in paidBack)
            _state.CurrenciesByKind[kind] = balance.ToSnapshot(kind);

        await SendBalancesAsync(
            paidBack.Select(x => new WalletCurrencyUpdateSnapshot
            {
                CurrencyKind = x.Kind,
                ChangedBy = x.Amount,
                Amount = x.Balance.Amount,
            }),
            ct
        );

        return ChargeRefundResult.Refunded;
    }

    /// <summary>
    /// Adds to the caller's save that the charge is closed and its price is back on the balances,
    /// which <paramref name="paidBack"/> then lists. Null when no charge is open, or a part of what
    /// it paid for was handed over.
    /// </summary>
    private async Task<OpenChargeSnapshot?> PayBackAsync(
        TurboDbContext dbCtx,
        MovementCause cause,
        MovementCause refund,
        List<(CurrencyKind Kind, int Amount, PlayerCurrencyEntity Balance)> paidBack,
        CancellationToken ct
    )
    {
        var row = await dbCtx.OpenCharges.FirstOrDefaultAsync(
            x => x.OperationId == cause.OperationId && x.PlayerEntityId == PlayerId.Value,
            ct
        );

        if (row is null || row.HandedOver > 0)
            return null;

        var charge = row.ToSnapshot();
        dbCtx.OpenCharges.Remove(row);

        // The i-th currency at the charge's i-th seq.
        foreach (var (paid, seq) in charge.Price.Select((x, i) => (x, i)))
        {
            var balance = await LoadOrAddBalanceAsync(dbCtx, paid.CurrencyKind, ct)
                ?? throw new InvalidOperationException(
                    $"Player {PlayerId} was charged {paid.CurrencyKind}, which the hotel no longer has."
                );

            balance.Amount = (int)Math.Min(int.MaxValue, (long)balance.Amount + paid.Amount);
            _movements.Record(
                dbCtx,
                Credited(
                    refund.StartingAt(charge.Cause.FirstSeq + seq),
                    paid.CurrencyKind,
                    paid.Amount
                )
            );
            paidBack.Add((paid.CurrencyKind, paid.Amount, balance));
        }

        return charge;
    }

    public async Task<bool> SettleChargeAsync(MovementCause cause, CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        dbCtx.HandOverPaid(cause);

        try
        {
            await dbCtx.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(
                ex,
                "The charge of player {PlayerId} for {Cause} {CauseRef} (operation {OperationId}) was closed before what it bought was handed over",
                PlayerId,
                cause.Cause,
                cause.CauseRef,
                cause.OperationId
            );

            return false;
        }

        return true;
    }

    /// <summary>
    /// Redraws balances that are saved. A failure here is logged and not thrown: the caller would
    /// take it for money that did not move.
    /// </summary>
    private async Task SendBalancesAsync(
        IEnumerable<WalletCurrencyUpdateSnapshot> updates,
        CancellationToken ct
    )
    {
        IReadOnlyList<IComposer> balances =
        [
            .. updates.Select(ToBalanceComposer).OfType<IComposer>(),
        ];

        if (balances.Count == 0)
            return;

        try
        {
            // Several currencies moved at once: one batch to the one player, in order.
            await _grainFactory.GetPlayerPresenceGrain(PlayerId).SendComposerAsync(balances, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "The balance of player {PlayerId} is saved but could not be sent",
                PlayerId
            );
        }
    }
}
