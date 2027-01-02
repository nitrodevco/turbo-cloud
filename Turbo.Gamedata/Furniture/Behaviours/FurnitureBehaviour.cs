using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Gamedata.Furniture.Behaviours;

/// <summary>
/// What a furni does that Habbo's furni data does not say, checked and whole: the logic it runs,
/// the extra data section that logic reads (<see cref="Data"/>, written as
/// <see cref="FurnitureExtraDataSections.ToDefinitionNode"/> writes it, so two that read the same
/// are the same text), who may use it and, for a crackable, how many states it draws. It is what
/// a pack's item says (<see cref="Of"/>), what the server knows of Habbo's furni
/// (<see cref="FurnitureBehaviourSet"/>) and what a definition holds (<see cref="Held"/>).
/// </summary>
internal sealed record FurnitureBehaviour(
    string Furni,
    string Logic,
    string Section,
    JsonObject Data,
    FurnitureUsageType? Usage,
    int? States
)
{
    /// <summary>
    /// Whether a crackable is walked on, where the server's own list says so. A pack's item does
    /// not say: its furni is as walkable as its definition.
    /// </summary>
    public bool Walkable { get; init; }

    /// <summary>A pack names every member a section has; one it has not is a typing mistake.</summary>
    private static readonly JsonSerializerOptions STRICT = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>The extra data section each of the three logics reads.</summary>
    public static string? SectionOf(string logic) =>
        logic switch
        {
            FurnitureBehaviours.CRACKABLE => CrackableData.SECTION,
            FurnitureBehaviours.VENDING_MACHINE => VendingMachineData.SECTION,
            FurnitureBehaviours.CRAFTING => CraftingData.SECTION,
            _ => null,
        };

    /// <summary>
    /// The definition's fields a behaviour on each of the three logics gives beside its section, by
    /// their furnidata keys: a crafting table's usage and a vending furni's states are its own.
    /// </summary>
    public static ImmutableArray<string> FieldsOf(string logic) =>
        logic switch
        {
            FurnitureBehaviours.CRACKABLE =>
            [
                FurnitureRecords.LOGIC_KEY,
                FurnitureRecords.USAGE_POLICY_KEY,
                FurnitureRecords.STATES_KEY,
            ],
            FurnitureBehaviours.VENDING_MACHINE =>
            [
                FurnitureRecords.LOGIC_KEY,
                FurnitureRecords.USAGE_POLICY_KEY,
            ],
            FurnitureBehaviours.CRAFTING => [FurnitureRecords.LOGIC_KEY],
            _ => [],
        };

    /// <summary>
    /// The behaviour <paramref name="item"/> says, with what it leaves out filled in. Throws
    /// <see cref="ArgumentException"/>, in words for whoever wrote the pack, for an item that
    /// names no furni, holds none or several of the three sections, or holds one the logic
    /// could not run.
    /// </summary>
    public static FurnitureBehaviour Of(FurnitureBehaviourItem item)
    {
        var furni = (item.Furni ?? string.Empty).Trim();

        if (furni.Length == 0)
            throw new ArgumentException("It names no furni.");

        var held = new[] { item.Crackable, item.Vending, item.Crafting }.Count(x => x is not null);

        if (held != 1)
            throw new ArgumentException(
                $"{furni} holds one of {CrackableData.SECTION}, {VendingMachineData.SECTION} and {CraftingData.SECTION}."
            );

        if (item.Usage is { } usage && !Enum.IsDefined(usage))
            throw new ArgumentException($"{furni}: there is no usage {(int)usage}.");

        if (item.Crackable is { } crackable)
        {
            var data = Read<CrackableData>(furni, CrackableData.SECTION, crackable);

            if (item.States is not > 0)
                throw new ArgumentException(
                    $"{furni}: a crackable says how many states it draws, at least 1."
                );

            if (data.Target < 1)
                throw new ArgumentException($"{furni}: a crackable takes at least 1 hit.");

            return new FurnitureBehaviour(
                furni,
                FurnitureBehaviours.CRACKABLE,
                CrackableData.SECTION,
                FurnitureExtraDataSections.ToDefinitionNode(data),
                item.Usage ?? FurnitureUsageType.Controller,
                item.States
            );
        }

        if (item.States is not null)
            throw new ArgumentException($"{furni}: only a crackable takes states.");

        if (item.Vending is { } vending)
        {
            var data = Read<VendingMachineData>(furni, VendingMachineData.SECTION, vending);

            if (data.HandItems.IsDefaultOrEmpty || data.HandItems.Any(x => x <= 0))
                throw new ArgumentException(
                    $"{furni}: a vending furni gives at least one hand item, each a number above 0."
                );

            return new FurnitureBehaviour(
                furni,
                FurnitureBehaviours.VENDING_MACHINE,
                VendingMachineData.SECTION,
                FurnitureExtraDataSections.ToDefinitionNode(data),
                item.Usage ?? FurnitureUsageType.Everybody,
                null
            );
        }

        if (item.Usage is not null)
            throw new ArgumentException($"{furni}: a crafting table takes no usage.");

        var recipes = Read<CraftingData>(furni, CraftingData.SECTION, item.Crafting!);
        var codes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var recipe in recipes.Recipes.IsDefault ? [] : recipes.Recipes)
        {
            if (string.IsNullOrWhiteSpace(recipe.Code) || string.IsNullOrWhiteSpace(recipe.Product))
                throw new ArgumentException($"{furni}: a recipe has a code and a product.");

            if (!codes.Add(recipe.Code))
                throw new ArgumentException($"{furni} has the recipe {recipe.Code} twice.");

            if (
                recipe.Ingredients.IsDefaultOrEmpty
                || recipe.Ingredients.Any(x => string.IsNullOrWhiteSpace(x.Furni) || x.Amount < 1)
            )
                throw new ArgumentException(
                    $"{furni}: the recipe {recipe.Code} takes at least one ingredient, each a furni and an amount of 1 or more."
                );
        }

        return new FurnitureBehaviour(
            furni,
            FurnitureBehaviours.CRAFTING,
            CraftingData.SECTION,
            FurnitureExtraDataSections.ToDefinitionNode(recipes),
            null,
            null
        );
    }

    /// <summary>
    /// The behaviour <paramref name="definition"/> holds: on one of the three logics, with that
    /// logic's section in its extra data. Null for any other definition. A section the logic
    /// can't read is still the hotel's own, and is held as it is written.
    /// </summary>
    public static FurnitureBehaviour? Held(FurnitureDefinitionEntity definition, ILogger logger)
    {
        if (
            definition.ProductType != ProductType.Floor
            || SectionOf(definition.Logic) is not { } section
            || StoredSection(definition.ExtraData, section) is not { } stored
        )
            return null;

        var data = definition.Logic switch
        {
            FurnitureBehaviours.CRACKABLE => Written<CrackableData>(definition, section, logger),
            FurnitureBehaviours.VENDING_MACHINE => Written<VendingMachineData>(
                definition,
                section,
                logger
            ),
            _ => Written<CraftingData>(definition, section, logger),
        };

        return new FurnitureBehaviour(
            definition.Name,
            definition.Logic,
            section,
            data
                ?? stored.DeepClone() as JsonObject
                ?? new JsonObject { [section] = stored.DeepClone() },
            definition.Logic == FurnitureBehaviours.CRAFTING ? null : definition.UsagePolicy,
            definition.Logic == FurnitureBehaviours.CRACKABLE ? definition.TotalStates : null
        );
    }

    /// <summary>
    /// The furni it names beside its own, by classname: what a crackable may hold, what a crafting
    /// table takes and makes.
    /// </summary>
    public IEnumerable<string> Others()
    {
        if (Section == CrackableData.SECTION)
        {
            var crackable = Read<CrackableData>(Furni, Section, Data);

            return Held(crackable.Rewards)
                .Concat(Held(crackable.Draws).SelectMany(x => Held(x.Rewards)))
                .SelectMany(x => Held(x.Also).Prepend(x.Furni))
                .OfType<string>()
                .Where(x => x.Length > 0);
        }

        return Section == CraftingData.SECTION
            ? Held(Read<CraftingData>(Furni, Section, Data).Recipes)
                .SelectMany(x => Held(x.Ingredients).Select(i => i.Furni).Prepend(x.Product))
            : [];

        static IEnumerable<T> Held<T>(ImmutableArray<T> list) => list.IsDefault ? [] : list;
    }

    /// <summary>The pack item that says this behaviour.</summary>
    public FurnitureBehaviourItem ToItem() =>
        new()
        {
            Furni = Furni,
            Usage = Usage,
            States = States,
            Crackable = Section == CrackableData.SECTION ? Data.DeepClone().AsObject() : null,
            Vending = Section == VendingMachineData.SECTION ? Data.DeepClone().AsObject() : null,
            Crafting = Section == CraftingData.SECTION ? Data.DeepClone().AsObject() : null,
        };

    private static TSection Read<TSection>(string furni, string section, JsonObject node)
        where TSection : class
    {
        try
        {
            return node.Deserialize<TSection>(STRICT)
                ?? throw new ArgumentException($"{furni}: its {section} section is empty.");
        }
        catch (JsonException ex)
        {
            throw new ArgumentException(
                $"{furni}: its {section} section can't be read: {ex.Message}"
            );
        }
    }

    private static JsonObject? Written<TSection>(
        FurnitureDefinitionEntity definition,
        string section,
        ILogger logger
    )
        where TSection : class =>
        FurnitureExtraDataSections.ReadDefinition<TSection>(definition.ExtraData, section, logger)
            is { } data
            ? FurnitureExtraDataSections.ToDefinitionNode(data)
            : null;

    /// <summary>The section as the extra data holds it, whatever it is; null when it holds none.</summary>
    private static JsonNode? StoredSection(string? extraData, string section)
    {
        if (string.IsNullOrWhiteSpace(extraData))
            return null;

        try
        {
            return
                JsonNode.Parse(extraData) is JsonObject root
                && root.TryGetPropertyValue(section, out var stored)
                ? stored
                : null;
        }
        catch (JsonException)
        {
            // Extra data that is no JSON holds no section, as the logic reads it.
            return null;
        }
    }
}
