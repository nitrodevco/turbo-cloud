namespace Turbo.Primitives.Inventory;

/// <summary>
/// Which avatar effects the hotel lets a player own: one it has, and not one it puts on avatars
/// itself (the inventory's settings). For code outside the inventory that offers
/// effects, so it never offers one a purchase would refuse.
/// </summary>
public interface IGivableEffects
{
    bool CanGive(int effectId);
}
