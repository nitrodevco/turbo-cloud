using System;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Turbo.Database.Furniture.Defaults;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.ExtraData;

namespace Turbo.Database.Furniture;

/// <summary>
/// The behaviour Habbo's furni have in Sulake's furni data (github 80O/FurniData: the XML data
/// to 2021, the Unity data since), by classname, which a hotel otherwise has to set by hand:
/// every new item is plain furniture until staff give it a logic. Their logic is known through
/// <see cref="StockFurnitureLogics"/>; what else it needs (a crackable's states and contents, a
/// vending machine's hand items) a definition on it is given from here when the furni library
/// imports it or fixes its logic (<c>FurnitureBehaviourApplier</c> in Turbo.Gamedata). What an
/// installed pack says of a furni (<c>content/furniture-behaviours.json</c>, <c>docs/packs.md</c>)
/// comes before what is here (<c>FurnitureBehaviourSet</c>).
/// <list type="bullet">
/// <item><c>crackable</c>: the six crackable classes. Each gets its asset's state count, its usage
/// (<c>&lt;everyone-can-use/&gt;</c> makes it everyone's, else room rights), whether it is walked on
/// (<c>&lt;stand/&gt;</c>: piñatas), and a <c>crackable</c> section from its product parameter and
/// class: the hits that crack it, the effect a hit needs, its hit achievements, who gets what
/// is inside (whoever cracks a <c>Public</c> one, else the owner) and where it goes (the
/// inventory for <c>CrackableInventoryProductRewardFurniture</c>, else the tile). What each
/// holds is not in Sulake's data: the Habbo Club and Builders Club boxes hold 14 or 31 days,
/// the rest what the Habbox Wiki's campaign pages, their illustrations and the hotel's own
/// texts say, with their odds where given and equal chances where not. Growth and evolution
/// chains give the next stage; some give several things at once (<c>draws</c>). One with no
/// known contents takes hits but is never cracked.</item>
/// <item><c>vending_machine</c>: <c>VendingMachineFurni</c>, <c>IceCreamMachineFurni</c> (both
/// animate state 1) and <c>HandItemProviderFurni</c> (static), with the hand items their
/// <c>&lt;drinks&gt;</c> list; for those newer than the XML data, an NFT copy's original's, the
/// hotel's own <c>handitemN</c> name for an item added with it, or the Habbox Wiki's list. All
/// everyone's, as 277 of the 280 in the XML data are.</item>
/// <item><c>effect_provider</c>: everyone's. Its classes are in the stock table, with the rest of
/// the effect furni, the Banzai teleporter and the Black Hole.</item>
/// <item><c>crafting</c>: the crafting tables, each with a <c>crafting</c> section of its recipes
/// (<see cref="FurnitureCraftingDefaults"/>), which are not in Sulake's data either.</item>
/// </list>
/// A furni the hotel only has as colour variants (<c>rare_icecream*0</c> to <c>*12</c>) is matched
/// by the name before its <c>*</c>.
/// </summary>
public static class FurnitureBehaviours
{
    public const string CRACKABLE = FurnitureBehaviourDefaults.CRACKABLE;
    public const string VENDING_MACHINE = FurnitureBehaviourDefaults.VENDING_MACHINE;
    public const string EFFECT_PROVIDER = FurnitureBehaviourDefaults.EFFECT_PROVIDER;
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

    /// <summary><see cref="CRACKABLE"/>, <see cref="VENDING_MACHINE"/> or <see cref="CRAFTING"/> for a class of one, else null.</summary>
    public static string? LogicOf(string className)
    {
        var name = BaseName(className);

        return CrackablesByName.ContainsKey(name) ? CRACKABLE
            : VendingByName.ContainsKey(name) ? VENDING_MACHINE
            : CraftingByName.ContainsKey(name) ? CRAFTING
            : null;
    }

    public static readonly FrozenDictionary<
        string,
        (int States, int Usage, bool Walkable, string Crackable)
    > CrackablesByName = FurnitureBehaviourDefaults
        .Crackables.ToDictionary(
            x => x.Name,
            x => (x.States, x.Usage, x.Walkable, x.Crackable),
            StringComparer.Ordinal
        )
        .ToFrozenDictionary(StringComparer.Ordinal);

    public static readonly FrozenDictionary<string, (int Usage, string Vending)> VendingByName =
        FurnitureVendingDefaults
            .Entries.ToDictionary(x => x.Name, x => (x.Usage, x.Vending), StringComparer.Ordinal)
            .ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Each crafting table's <c>crafting</c> section, written as a hotel's own is: only what differs from the record's.</summary>
    public static readonly FrozenDictionary<string, string> CraftingByName =
        FurnitureCraftingDefaults
            .Entries.ToDictionary(
                x => x.Name,
                x => CraftingSection(x.Achievement, x.Recipes),
                StringComparer.Ordinal
            )
            .ToFrozenDictionary(StringComparer.Ordinal);

    private static string CraftingSection(string? achievement, ImmutableArray<string> recipes)
    {
        var list = new JsonArray();

        foreach (var recipe in recipes)
        {
            var parts = recipe.Split('=');
            var ingredients = new JsonArray();

            foreach (var ingredient in parts[1].Split(','))
            {
                var furni = ingredient.Split(':');
                var line = new JsonObject { ["furni"] = furni[0] };

                if (furni.Length > 1)
                    line["amount"] = int.Parse(furni[1], CultureInfo.InvariantCulture);

                ingredients.Add(line);
            }

            var entry = new JsonObject { ["code"] = parts[0], ["product"] = parts[0] };

            if (achievement is not null)
                entry["achievement"] = achievement;

            entry["ingredients"] = ingredients;
            list.Add(entry);
        }

        return new JsonObject { ["recipes"] = list }.ToJsonString();
    }
}
