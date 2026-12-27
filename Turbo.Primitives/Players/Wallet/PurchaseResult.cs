using Turbo.Primitives.Players.Enums.Wallet;

namespace Turbo.Primitives.Players.Wallet;

/// <summary>
/// How a purchase ended. <paramref name="Goods"/> is what handing it over answered; null unless it
/// was bought, and also when it was bought but the answer was lost on the way (the database says
/// it landed). <paramref name="Debit"/> is what the wallet said to the price.
/// </summary>
public sealed record PurchaseResult<T>(PurchaseOutcome Outcome, T? Goods, WalletDebitResult Debit)
    where T : class
{
    public bool IsBought => Outcome == PurchaseOutcome.Bought;
}
