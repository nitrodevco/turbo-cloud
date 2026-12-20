using System;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.ExtraData;

namespace Turbo.Database.Furniture;

/// <summary>
/// The logics of the behaviours Habbo's furni data does not say, which a pack brings instead
/// (<c>content/furniture-behaviours.json</c>, <c>docs/packs.md</c>): what a crackable holds, the
/// hand items a vending furni gives, a crafting table's recipes. A hotel without such a pack has
/// those furni with nothing in them, on whatever logic Habbo's own files name for them. Nothing
/// of them is kept here: the furni library reads the installed packs
/// (<c>FurnitureBehaviourLibrary</c> in Turbo.Gamedata) as it makes a definition or sets its
/// logic. The effect providers are known by the stock table (<see cref="StockFurnitureLogics"/>).
/// </summary>
public static class FurnitureBehaviours
{
    public const string CRACKABLE = "crackable";
    public const string VENDING_MACHINE = "vending_machine";
    public const string EFFECT_PROVIDER = "effect_provider";
    public const string CRAFTING = CraftingData.LOGIC_NAME;

    /// <summary>The classname before its colour variant mark (<c>rare_icecream*3</c> is <c>rare_icecream</c>).</summary>
    public static string BaseName(string className)
    {
        var mark = className.IndexOf('*', StringComparison.Ordinal);

        return mark > 0 ? className[..mark] : className;
    }

    /// <summary>Whether a definition on this logic may take the behaviour: the defaults, or the behaviour's own.</summary>
    public static bool MayTake(string logic, string behaviourLogic) =>
        logic is DefaultFurnitureLogic.FLOOR or "none" or "" || logic == behaviourLogic;
}
