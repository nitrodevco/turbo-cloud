using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Primitives.Orleans;

/// <summary>Charging a player and handing over what they paid for, as one operation.</summary>
public static class PurchaseExtensions
{
    /// <summary>
    /// Buys one thing: takes <paramref name="price"/>, then runs <paramref name="handOver"/>. The
    /// debit opens a charge that only two things can close, and never both: the transaction that
    /// makes what was bought, and the refund. So whatever fails, and wherever the server stops,
    /// the player ends with the goods or with the money (docs/purchases.md).
    /// <para>
    /// <paramref name="handOver"/> is given the cause to make the goods under, numbered after the
    /// price's movements. The transaction that makes them calls <c>HandOverPaid</c> with it (the
    /// furniture custody does); what is made outside the database is bought with
    /// <see cref="BuyUnrecordedAsync{T}"/>. It answers null when it could not hand anything over;
    /// a throw does the same, and reaches the caller once the price is on its way back.
    /// </para>
    /// </summary>
    public static Task<PurchaseResult<T>> BuyAsync<T>(
        this IGrainFactory factory,
        PlayerId buyer,
        List<WalletDebitRequest> price,
        MovementCause cause,
        Func<MovementCause, Task<T?>> handOver,
        ILogger logger,
        CancellationToken ct
    )
        where T : class => factory.BuyAsync(buyer, price, [], cause, handOver, logger, ct);

    /// <summary>
    /// <see cref="BuyAsync{T}(IGrainFactory, PlayerId, List{WalletDebitRequest}, MovementCause, Func{MovementCause, Task{T}}, ILogger, CancellationToken)"/>
    /// of several parts, each made by a grain of its own and so in a transaction of its own.
    /// Until the first is made the price can go back; from then on the rest is owed, and the
    /// server hands over what <paramref name="handOver"/> did not get to.
    /// </summary>
    public static async Task<PurchaseResult<T>> BuyAsync<T>(
        this IGrainFactory factory,
        PlayerId buyer,
        List<WalletDebitRequest> price,
        ImmutableArray<OwedPart> owed,
        MovementCause cause,
        Func<MovementCause, Task<T?>> handOver,
        ILogger logger,
        CancellationToken ct
    )
        where T : class
    {
        var debit = WalletDebitResult.Success();

        if (price.Count > 0)
        {
            try
            {
                debit = await factory
                    .GetPlayerWalletGrain(buyer)
                    .ChargeAsync(price, owed, cause, ct)
                    .ConfigureAwait(true);
            }
            catch
            {
                // The answer is lost, not the debit: the wallet may have taken the price.
                await factory.RefundAsync(buyer, cause, logger).ConfigureAwait(true);

                throw;
            }

            if (!debit.Succeeded)
            {
                // No failure named means the write failed, which can hide a commit that did not.
                if (debit.Failure is null)
                    await factory.RefundAsync(buyer, cause, logger).ConfigureAwait(true);

                return new(PurchaseOutcome.NotCharged, null, debit);
            }
        }

        var goodsCause = cause.StartingAt(cause.FirstSeq + price.Count);

        if (debit.ChargeOpened)
            goodsCause = goodsCause.HandingOver(ChargePart.Whole);

        T? goods;

        try
        {
            goods = await handOver(goodsCause).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            if (
                !debit.ChargeOpened
                || await factory.RefundAsync(buyer, cause, logger).ConfigureAwait(true)
                    != ChargeRefundResult.NothingToRefund
            )
                throw;

            // It was made and saved, and only then did something fail: the purchase stands.
            logger.LogError(
                ex,
                "What player {PlayerId} bought for {Cause} {CauseRef} (operation {OperationId}) was handed over, but the purchase failed after it",
                buyer.Value,
                cause.Cause,
                cause.CauseRef,
                cause.OperationId
            );

            return new(PurchaseOutcome.Bought, null, debit);
        }

        if (goods is not null)
            return new(PurchaseOutcome.Bought, goods, debit);

        if (price.Count > 0)
            logger.LogWarning(
                "What player {PlayerId} paid for {Cause} {CauseRef} (operation {OperationId}) could not be handed over; the price goes back",
                buyer.Value,
                cause.Cause,
                cause.CauseRef,
                cause.OperationId
            );

        if (
            debit.ChargeOpened
            && await factory.RefundAsync(buyer, cause, logger).ConfigureAwait(true)
                == ChargeRefundResult.NothingToRefund
        )
            return new(PurchaseOutcome.Bought, null, debit);

        return new(PurchaseOutcome.Refused, null, debit);
    }

    /// <summary>
    /// Buys something no transaction makes: a plugin's own goods, a published photo, a room's
    /// memory. The charge is closed right after <paramref name="handOver"/> answers, so a server
    /// that stops in between gives the price back for something handed over: the player's gain,
    /// never their loss.
    /// </summary>
    public static Task<PurchaseResult<T>> BuyUnrecordedAsync<T>(
        this IGrainFactory factory,
        PlayerId buyer,
        List<WalletDebitRequest> price,
        MovementCause cause,
        Func<MovementCause, Task<T?>> handOver,
        ILogger logger,
        CancellationToken ct
    )
        where T : class =>
        factory.BuyAsync(
            buyer,
            price,
            cause,
            async goodsCause =>
            {
                var goods = await handOver(goodsCause).ConfigureAwait(true);

                if (goods is not null && goodsCause.Charge is not null)
                    await factory.SettleAsync(buyer, goodsCause, logger).ConfigureAwait(true);

                return goods;
            },
            logger,
            ct
        );

    private static async Task SettleAsync(
        this IGrainFactory factory,
        PlayerId buyer,
        MovementCause cause,
        ILogger logger
    )
    {
        try
        {
            // Not the caller's token: what was paid for is handed over, whoever has left.
            await factory
                .GetPlayerWalletGrain(buyer)
                .SettleChargeAsync(cause, CancellationToken.None)
                .ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // Not thrown: that would refund at once what the recovery refunds at worst.
            logger.LogError(
                ex,
                "The charge of player {PlayerId} for {Cause} {CauseRef} (operation {OperationId}) could not be closed after it was handed over",
                buyer.Value,
                cause.Cause,
                cause.CauseRef,
                cause.OperationId
            );
        }
    }

    /// <summary>
    /// Gives the price back unless what it bought was handed over. Null when the wallet could not
    /// say: the charge is still open, and the server settles it later.
    /// </summary>
    private static async Task<ChargeRefundResult?> RefundAsync(
        this IGrainFactory factory,
        PlayerId buyer,
        MovementCause cause,
        ILogger logger
    )
    {
        try
        {
            // Not the caller's token: a refund that has started must not be abandoned.
            return await factory
                .GetPlayerWalletGrain(buyer)
                .RefundChargeAsync(cause, CancellationToken.None)
                .ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Could not refund player {PlayerId} for {Cause} {CauseRef} (operation {OperationId}) now; the charge stays open and is settled later",
                buyer.Value,
                cause.Cause,
                cause.CauseRef,
                cause.OperationId
            );

            return null;
        }
    }
}
