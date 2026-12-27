namespace Turbo.Primitives.Players.Enums.Wallet;

/// <summary>What became of a charge asked to be given back.</summary>
public enum ChargeRefundResult
{
    /// <summary>The price is back in the wallet, now or by an earlier call.</summary>
    Refunded,

    /// <summary>
    /// There is nothing to give back: what it paid for was handed over, or some of it was and the
    /// rest still will be, or nothing was charged.
    /// </summary>
    NothingToRefund,
}
