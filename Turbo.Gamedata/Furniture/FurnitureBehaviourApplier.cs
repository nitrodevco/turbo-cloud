using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// Gives a definition what its logic needs, by its classname: from the behaviour an installed
/// pack or else the server has for it (<see cref="FurnitureBehaviourSet"/>: a crackable its
/// states, usage and contents, a vending furni its hand items, a crafting table its recipes),
/// else from the stock table (<see cref="StockFurnitureLogics"/>: an effect provider everyone's
/// use, a rare seed or rebreed product the rarities it reaches). The furni library applies it to
/// each definition it imports from Habbo and each whose logic it sets, so a fridge arrives handing drinks out and a
/// crackable knowing what it holds. The logic itself is decided before
/// (<see cref="FurnitureDrafts"/>).
/// </summary>
internal static class FurnitureBehaviourApplier
{
    /// <summary>
    /// Gives the definition what its logic needs, as far as its class is known for that logic. A
    /// section it already holds is kept: staff may have changed it. Whether anything changed.
    /// </summary>
    public static bool Apply(FurnitureDefinitionEntity definition, FurnitureBehaviourSet behaviours)
    {
        if (definition.ProductType != ProductType.Floor)
            return false;

        var before = (
            definition.TotalStates,
            definition.UsagePolicy,
            definition.CanWalk,
            definition.ExtraData
        );

        if (
            behaviours.Find(definition.Name) is { } behaviour
            && behaviour.Logic == definition.Logic
        )
            Give(definition, behaviour, replace: false);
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
    /// Gives the definition the behaviour whole: its logic, its usage and states where the
    /// behaviour says them, and its section beside whatever else the extra data holds. A section
    /// the definition already holds stays unless <paramref name="replace"/>.
    /// </summary>
    public static void Give(
        FurnitureDefinitionEntity definition,
        FurnitureBehaviour behaviour,
        bool replace
    )
    {
        definition.Logic = behaviour.Logic;

        if (behaviour.States is { } states)
            definition.TotalStates = states;

        if (behaviour.Usage is { } usage)
            definition.UsagePolicy = usage;

        if (behaviour.Walkable)
            definition.CanWalk = true;

        var data = Sections(definition.ExtraData);

        if (!replace && data.ContainsKey(behaviour.Section))
            return;

        data[behaviour.Section] = behaviour.Data.DeepClone();
        definition.ExtraData = data.ToJsonString();
    }

    /// <summary>
    /// Takes the section of the definition's own logic out of its extra data, and leaves the rest
    /// of it, its logic, usage and states as they are. One of Habbo's furni gets back what the
    /// server knows of it on that logic. Whether it held a section.
    /// </summary>
    public static bool Take(FurnitureDefinitionEntity definition)
    {
        if (FurnitureBehaviour.SectionOf(definition.Logic) is not { } section)
            return false;

        var data = Sections(definition.ExtraData);

        if (!data.Remove(section))
            return false;

        definition.ExtraData = data.Count == 0 ? null : data.ToJsonString();

        if (
            FurnitureBehaviourSet.HabbosOf(definition.Name) is { } habbos
            && habbos.Logic == definition.Logic
        )
            Give(definition, habbos, replace: true);

        return true;
    }

    /// <summary>The extra data's sections; none for extra data that is no JSON object.</summary>
    private static JsonObject Sections(string? extraData)
    {
        try
        {
            return JsonNode.Parse(extraData ?? string.Empty) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
