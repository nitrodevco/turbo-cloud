using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// Gives a definition what its logic needs from Sulake's furni data
/// (<see cref="FurnitureBehaviours"/>) and the stock table (<see cref="StockFurnitureLogics"/>),
/// by its classname: a crackable its states, usage and contents, a vending machine its hand
/// items, a crafting table its recipes, an effect provider everyone's use, a rare seed or rebreed product the rarities it
/// reaches. The furni library applies it to each definition it imports from Habbo and each whose
/// logic it sets, so a fridge arrives handing drinks out and a crackable knowing what it holds.
/// The logic itself is decided before (<see cref="FurnitureDrafts"/>).
/// </summary>
internal static class FurnitureBehaviourApplier
{
    /// <summary>
    /// Gives the definition what its logic needs, as far as its class is known for that logic. A
    /// section it already holds is kept: staff may have changed it. Whether anything changed.
    /// </summary>
    public static bool Apply(FurnitureDefinitionEntity definition)
    {
        if (definition.ProductType != ProductType.Floor)
            return false;

        var name = FurnitureBehaviours.BaseName(definition.Name);
        var before = (
            definition.TotalStates,
            definition.UsagePolicy,
            definition.CanWalk,
            definition.ExtraData
        );

        if (
            definition.Logic == FurnitureBehaviours.CRACKABLE
            && FurnitureBehaviours.CrackablesByName.TryGetValue(name, out var crackable)
        )
        {
            definition.TotalStates = crackable.States;
            definition.UsagePolicy = (FurnitureUsageType)crackable.Usage;
            definition.CanWalk = definition.CanWalk || crackable.Walkable;
            definition.ExtraData = WithSection(
                definition.ExtraData,
                CrackableData.SECTION,
                crackable.Crackable
            );
        }
        else if (
            definition.Logic == FurnitureBehaviours.VENDING_MACHINE
            && FurnitureBehaviours.VendingByName.TryGetValue(name, out var vending)
        )
        {
            definition.UsagePolicy = (FurnitureUsageType)vending.Usage;
            definition.ExtraData = WithSection(
                definition.ExtraData,
                VendingMachineData.SECTION,
                vending.Vending
            );
        }
        else if (
            definition.Logic == FurnitureBehaviours.CRAFTING
            && FurnitureBehaviours.CraftingByName.TryGetValue(name, out var crafting)
        )
        {
            definition.ExtraData = WithSection(
                definition.ExtraData,
                CraftingData.SECTION,
                crafting
            );
        }
        else if (StockFurnitureLogics.LogicOf(definition.Name) == definition.Logic)
        {
            if (definition.Logic == FurnitureBehaviours.EFFECT_PROVIDER)
                definition.UsagePolicy = FurnitureUsageType.Everybody;

            // What a rare seed or a rebreed product reaches, and that the Banzai puck plays
            // Banzai: only over no extra data of its own.
            if (
                string.IsNullOrEmpty(definition.ExtraData)
                && StockFurnitureLogics.ExtraDataOf(definition.Name) is { } extraData
            )
                definition.ExtraData = extraData;
        }

        return before
            != (
                definition.TotalStates,
                definition.UsagePolicy,
                definition.CanWalk,
                definition.ExtraData
            );
    }

    /// <summary>
    /// The extra data with the section set, kept beside whatever else it holds; as it is when it
    /// holds the section already.
    /// </summary>
    private static string? WithSection(string? extraData, string section, string json)
    {
        JsonObject data;

        try
        {
            data = JsonNode.Parse(extraData ?? string.Empty) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            data = new JsonObject();
        }

        if (data.ContainsKey(section))
            return extraData;

        data[section] = JsonNode.Parse(json);

        return data.ToJsonString();
    }
}
