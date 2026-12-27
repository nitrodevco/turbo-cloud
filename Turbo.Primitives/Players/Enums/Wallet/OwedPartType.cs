namespace Turbo.Primitives.Players.Enums.Wallet;

/// <summary>What one part of a purchase is. Kept in <c>open_charges</c> by number: never renumber.</summary>
public enum OwedPartType
{
    /// <summary>
    /// The furni, pets and bots, or whatever else only the purchase itself can make. Always the
    /// first part: until it is made the charge can be given back, so it is never made later.
    /// </summary>
    Goods = 0,

    /// <summary>Copies of an avatar effect.</summary>
    Effect = 1,

    Badge = 2,

    /// <summary>Days of a subscription.</summary>
    Membership = 3,

    /// <summary>Furni added to the Builders Club borrow limit.</summary>
    FurniLimit = 4,
}
