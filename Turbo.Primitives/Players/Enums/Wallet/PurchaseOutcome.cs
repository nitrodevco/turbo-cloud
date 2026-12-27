namespace Turbo.Primitives.Players.Enums.Wallet;

/// <summary>How a purchase made through <c>IGrainFactory.BuyAsync</c> ended.</summary>
public enum PurchaseOutcome
{
    /// <summary>The wallet refused or could not take the price: nothing moved.</summary>
    NotCharged,

    /// <summary>What was paid for could not be handed over, and the price goes back.</summary>
    Refused,

    /// <summary>What was paid for is the player's.</summary>
    Bought,
}
