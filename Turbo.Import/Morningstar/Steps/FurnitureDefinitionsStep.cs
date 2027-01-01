using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Furniture;
using Turbo.Import.Morningstar.Formats;
using Turbo.Import.Source;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Texts;

namespace Turbo.Import.Morningstar.Steps;

/// <summary>
/// Turbo's furniture definition for every Morningstar <c>items_base</c> row, matched the way
/// Turbo's own gamedata import matches: by type and classname (<c>item_name</c>), in any case. A
/// definition the target has is used as it is, logic and all, so a hotel that imported Habbo's
/// furnidata into Turbo first keeps Turbo's behaviour for every Habbo item. What the target lacks
/// (a hotel's custom furni) is created from Morningstar's row, its logic chosen by
/// <see cref="InteractionLogic"/>, with its vending items and crackable rewards as definition
/// sections.
/// <para>
/// Effects, badges, bots, pets and club are pseudo-items in <c>items_base</c> that never become
/// furniture; they are kept for the catalog only.
/// </para>
/// </summary>
internal sealed class FurnitureDefinitionsStep : IImportStep
{
    public const string TABLE = "furniture_definitions";

    private const string BANZAI_PUCK_INTERACTION = "battlebanzai_puck";

    public string Name => "furniture definitions";

    public async Task RunAsync(ImportContext ctx, CancellationToken ct)
    {
        // Whole rows: what a definition runs can depend on its classname, category and custom
        // params, not only its logic column.
        var existing = await ctx
            .Db.FurnitureDefinitions.AsNoTracking()
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // The oldest definition of a classname wins, as in Turbo's own import. Logic here is the
        // definition's logic column, which its room runs.
        var byName =
            new Dictionary<
                (ProductType, string),
                (int Id, string Name, string Logic, FurnitureCategory Category)
            >();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sprites = new HashSet<(int, ProductType, FurnitureCategory)>();
        var maxSprite = new Dictionary<ProductType, int>();

        foreach (var def in existing.OrderBy(x => x.Id))
        {
            byName.TryAdd(
                (def.ProductType, def.Name.ToLowerInvariant()),
                (def.Id, def.Name, def.Logic, def.FurniCategory)
            );
            names.Add(def.Name);
            sprites.Add((def.SpriteId, def.ProductType, def.FurniCategory));
            maxSprite[def.ProductType] = Math.Max(
                maxSprite.GetValueOrDefault(def.ProductType),
                def.SpriteId
            );
        }

        var bases = await ReadBasesAsync(ctx, ct).ConfigureAwait(false);
        var clothing = await ReadClothingAsync(ctx, ct).ConfigureAwait(false);
        var crackables = await ReadCrackablesAsync(ctx, bases, ct).ConfigureAwait(false);
        var crafting = await ReadCraftingAsync(ctx, bases, ct).ConfigureAwait(false);

        foreach (var item in bases.Values)
        {
            ctx.BaseItems[item.Id] = item;

            if (item.Type is not (ProductType.Floor or ProductType.Wall))
                continue;

            if (byName.TryGetValue((item.Type, item.Name.ToLowerInvariant()), out var match))
            {
                ctx.Definitions[item.Id] = new DefinitionRef(
                    match.Id,
                    match.Name,
                    match.Logic,
                    item.Type,
                    match.Category,
                    item.Interaction
                );

                continue;
            }

            if (item.Name.Length == 0 || names.Contains(item.Name))
            {
                ctx.Report.Note(
                    "item base left out: its classname is empty or taken by the other kind of furni",
                    $"items_base {item.Id} '{item.Name}'"
                );

                continue;
            }

            var entity = Create(ctx, item, clothing, crackables, crafting);

            if (!sprites.Add((entity.SpriteId, entity.ProductType, entity.FurniCategory)))
            {
                var free = maxSprite.GetValueOrDefault(entity.ProductType) + 1;

                ctx.Report.Note(
                    "furniture definition given another sprite id: Turbo has one with the same",
                    $"'{item.Name}' sprite {entity.SpriteId} is now {free}"
                );
                entity.SpriteId = free;
                sprites.Add((free, entity.ProductType, entity.FurniCategory));
            }

            maxSprite[entity.ProductType] = Math.Max(
                maxSprite.GetValueOrDefault(entity.ProductType),
                entity.SpriteId
            );
            names.Add(entity.Name);

            var id = await ctx.AddSetupAsync(entity, TABLE, ct).ConfigureAwait(false);

            byName[(item.Type, item.Name.ToLowerInvariant())] = (
                id,
                entity.Name,
                entity.Logic,
                entity.FurniCategory
            );
            ctx.Definitions[item.Id] = new DefinitionRef(
                id,
                entity.Name,
                entity.Logic,
                item.Type,
                entity.FurniCategory,
                item.Interaction
            );
        }
    }

    /// <summary>
    /// The logic a definition the import makes gets: the one its interaction stands for, else the
    /// one the target registers under its classname (a colour variant's, its base item's), else
    /// the one the target knows it by (<see cref="StockFurnitureLogics"/>: by its classname, its
    /// custom params or its special type), else plain furniture.
    /// </summary>
    private static string LogicOf(
        ImportContext ctx,
        BaseItem item,
        FurnitureCategory category,
        int totalStates,
        string customParams
    )
    {
        var registered = ctx.Options.LogicKeys[item.Type];
        var logic = InteractionLogic.For(item.Interaction, item.Type, registered);

        if (!DefaultFurnitureLogic.IsDefault(logic))
            return logic;

        var baseName = FurnitureBehaviours.BaseName(item.Name);

        if (registered.Contains(baseName))
            return baseName;

        return
            StockFurnitureLogics.LogicOf(item.Name, category, totalStates, customParams)
                is { } stock
            && registered.Contains(stock)
            ? stock
            : logic;
    }

    private static FurnitureDefinitionEntity Create(
        ImportContext ctx,
        BaseItem item,
        IReadOnlyDictionary<string, string> clothing,
        IReadOnlyDictionary<int, JsonObject> crackables,
        IReadOnlyDictionary<int, JsonNode> crafting
    )
    {
        var category = InteractionLogic.Category(item.Interaction, item.Name, item.Type);
        var row = item.Row;
        var sections = new JsonObject();
        var totalStates = Math.Max(0, row.Int("interaction_modes_count", 1));

        var customParams = row.Text("customparams").Trim();
        var logic = LogicOf(ctx, item, category, totalStates, customParams);

        if (logic.StartsWith("effect_", StringComparison.Ordinal))
        {
            // Turbo reads an effect furni's effect id from custom_params.
            var effect = row.Int("effect_id_male");

            if (effect <= 0)
                effect = row.Int("effect_id_female");

            if (effect > 0)
                customParams = effect.ToString(CultureInfo.InvariantCulture);

            // A trap's say how long it holds too; Morningstar keeps that in a setting by the
            // furni's name (hotel.item.trap.<name>), 3000 until a hotel changes it.
            if (effect > 0 && logic == "effect_trap")
                customParams += ",3000";
        }
        else if (logic == "purchasable_clothing" && clothing.TryGetValue(item.Name, out var sets))
            customParams = sets;

        if (logic == FurnitureBehaviours.VENDING_MACHINE)
        {
            var handItems = new List<int>();

            foreach (
                var part in row.Text("vending_ids")
                    .Split([',', ';'], StringSplitOptions.TrimEntries)
            )
                if (int.TryParse(part, out var handItem) && handItem > 0)
                    handItems.Add(handItem);

            if (handItems.Count > 0)
                sections[VendingMachineData.SECTION] = FurnitureExtraDataSections.ToNode(
                    new VendingMachineData { HandItems = [.. handItems] }
                );
        }

        // Morningstar's Banzai puck is an interaction of its own; here it is the pushable its
        // extra data says plays Banzai.
        if (
            string.Equals(
                item.Interaction,
                BANZAI_PUCK_INTERACTION,
                StringComparison.OrdinalIgnoreCase
            )
        )
            sections[PushableData.SECTION] = JsonNode.Parse(StockFurnitureLogics.BANZAI_PUCK)![
                PushableData.SECTION
            ]!.DeepClone();

        // Written as Turbo's own crackable defaults are: only what differs from the record's.
        if (
            logic == FurnitureBehaviours.CRACKABLE
            && crackables.TryGetValue(item.Id, out var crackable)
        )
            sections[CrackableData.SECTION] = crackable;

        // The hotel's own recipes for the table, else Habbo's when it is one of Habbo's tables.
        if (logic == FurnitureBehaviours.CRAFTING)
        {
            if (crafting.TryGetValue(item.Id, out var recipes))
                sections[CraftingData.SECTION] = recipes;
            else if (
                FurnitureBehaviours.CraftingByName.TryGetValue(
                    FurnitureBehaviours.BaseName(item.Name),
                    out var stock
                )
            )
                sections[CraftingData.SECTION] = JsonNode.Parse(stock);
        }

        return new FurnitureDefinitionEntity
        {
            SpriteId = item.Sprite,
            Name = item.Name,
            PublicName = row.String("public_name") is { } publicName
                ? ClientText.Truncate(publicName, FurnitureDefinitionEntity.PUBLIC_NAME_MAX_LENGTH)
                : null,
            ProductType = item.Type,
            FurniCategory = category,
            Logic = logic,
            TotalStates = totalStates,
            Width = Math.Max(1, row.Int("width", 1)),
            Length = Math.Max(1, row.Int("length", 1)),
            StackHeight = Math.Max(0, row.Double("stack_height")),
            CanStack = row.Bool("allow_stack", true),
            CanWalk = row.Bool("allow_walk"),
            CanSit = row.Bool("allow_sit"),
            CanLay = row.Bool("allow_lay"),
            CanRecycle = row.Bool("allow_recycle"),
            CanTrade = row.Bool("allow_trade", true),
            CanGroup = row.Bool("allow_inventory_stack", true),
            CanSell = row.Bool("allow_marketplace_sell", true),
            UsagePolicy = FurnitureUsageType.Controller,
            CustomParams =
                customParams.Length == 0
                    ? null
                    : ClientText.Truncate(
                        customParams,
                        FurnitureDefinitionEntity.CUSTOM_PARAMS_MAX_LENGTH
                    ),
            ExtraData = sections.Count == 0 ? null : sections.ToJsonString(),
        };
    }

    /// <summary>Every items_base row, read once: the catalog and the crackables name others by id.</summary>
    private static async Task<SortedDictionary<int, BaseItem>> ReadBasesAsync(
        ImportContext ctx,
        CancellationToken ct
    )
    {
        var bases = new SortedDictionary<int, BaseItem>();

        await foreach (
            var row in ctx.Source.ReadAsync("items_base", "id", ct).ConfigureAwait(false)
        )
        {
            var id = row.Int("id");

            bases[id] = new BaseItem(
                id,
                row.Text("item_name").Trim(),
                row.Int("sprite_id"),
                TypeOf(row.Text("type", "s")),
                row.Text("interaction_type", "default").Trim().ToLowerInvariant(),
                row.Detach()
            );
        }

        return bases;
    }

    /// <summary>catalog_clothing by the clothing furni's classname: the figure set ids it unlocks.</summary>
    /// <summary>
    /// <c>catalog_clothing</c>, read once for the import (<see cref="ImportContext.Clothing"/>):
    /// answers each clothing furni's figure sets by name, as Turbo's custom params list them.
    /// </summary>
    private static async Task<Dictionary<string, string>> ReadClothingAsync(
        ImportContext ctx,
        CancellationToken ct
    )
    {
        await foreach (
            var row in ctx.Source.ReadAsync("catalog_clothing", "id", ct).ConfigureAwait(false)
        )
        {
            var sets = new List<int>();

            foreach (var part in row.Text("setid").Split(',', StringSplitOptions.TrimEntries))
                if (int.TryParse(part, out var set) && set > 0)
                    sets.Add(set);

            ctx.Clothing[row.Int("id")] = new ClothingItem(row.Text("name").Trim(), sets);
        }

        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in ctx.Clothing.Values)
            byName.TryAdd(item.Name, string.Join(',', item.SetIds));

        return byName;
    }

    /// <summary>
    /// <c>crafting_altars_recipes</c>, <c>crafting_recipes</c> and
    /// <c>crafting_recipes_ingredients</c> as Turbo's definition section, by the table's base
    /// item: each enabled recipe under its <c>product_name</c>, the code the client asks for it
    /// by, with its reward and ingredients by classname. A recipe whose reward or an ingredient
    /// is no furni is left out and reported, and so is the limit of a limited one, which Turbo's
    /// recipes do not have.
    /// </summary>
    private static async Task<Dictionary<int, JsonNode>> ReadCraftingAsync(
        ImportContext ctx,
        IReadOnlyDictionary<int, BaseItem> bases,
        CancellationToken ct
    )
    {
        var ingredients = new Dictionary<int, List<CraftingIngredientData>>();
        var incomplete = new HashSet<int>();

        await foreach (
            var row in ctx
                .Source.ReadAsync("crafting_recipes_ingredients", "recipe_id", ct)
                .ConfigureAwait(false)
        )
        {
            var recipeId = row.Int("recipe_id");

            if (!bases.TryGetValue(row.Int("item_id"), out var ingredient) || !IsFurni(ingredient))
            {
                incomplete.Add(recipeId);

                continue;
            }

            if (!ingredients.TryGetValue(recipeId, out var lines))
                ingredients[recipeId] = lines = [];

            lines.Add(
                new CraftingIngredientData
                {
                    Furni = ingredient.Name,
                    Amount = Math.Max(1, row.Int("amount", 1)),
                }
            );
        }

        var recipes = new Dictionary<int, CraftingRecipeData>();

        await foreach (
            var row in ctx.Source.ReadAsync("crafting_recipes", "id", ct).ConfigureAwait(false)
        )
        {
            var id = row.Int("id");
            var code = row.Text("product_name").Trim();

            if (!row.Bool("enabled", true))
                continue;

            if (
                code.Length == 0
                || incomplete.Contains(id)
                || !ingredients.TryGetValue(id, out var lines)
                || !bases.TryGetValue(row.Int("reward"), out var reward)
                || !IsFurni(reward)
            )
            {
                ctx.Report.Note(
                    "crafting recipe left out: its reward or an ingredient is no furni",
                    $"crafting_recipes {id} '{code}'"
                );

                continue;
            }

            if (row.Bool("limited"))
                ctx.Report.Note(
                    "crafting recipe imported without its limit",
                    $"crafting_recipes {id} '{code}' ({row.Int("remaining")} left)"
                );

            recipes[id] = new CraftingRecipeData
            {
                Code = code,
                Product = reward.Name,
                Secret = row.Bool("secret"),
                Achievement = row.Text("achievement").Trim() is { Length: > 0 } achievement
                    ? achievement
                    : null,
                Ingredients = [.. lines],
            };
        }

        var byTable = new Dictionary<int, List<CraftingRecipeData>>();

        await foreach (
            var row in ctx
                .Source.ReadAsync("crafting_altars_recipes", "altar_id", ct)
                .ConfigureAwait(false)
        )
        {
            if (!recipes.TryGetValue(row.Int("recipe_id"), out var recipe))
                continue;

            var tableId = row.Int("altar_id");

            if (!byTable.TryGetValue(tableId, out var list))
                byTable[tableId] = list = [];

            // A table lists a recipe once: the client asks for it by its code.
            if (!list.Exists(x => x.Code == recipe.Code))
                list.Add(recipe);
        }

        return byTable.ToDictionary(
            x => x.Key,
            x => FurnitureExtraDataSections.ToNode(new CraftingData { Recipes = [.. x.Value] })!
        );
    }

    private static bool IsFurni(BaseItem item) =>
        item.Name.Length > 0 && item.Type is ProductType.Floor or ProductType.Wall;

    /// <summary>
    /// <c>items_crackable</c> as Turbo's definition section: the hits needed and each prize
    /// (<c>baseId:chance;...</c>) by classname, its chance its weight.
    /// </summary>
    private static async Task<Dictionary<int, JsonObject>> ReadCrackablesAsync(
        ImportContext ctx,
        IReadOnlyDictionary<int, BaseItem> bases,
        CancellationToken ct
    )
    {
        var crackables = new Dictionary<int, JsonObject>();

        await foreach (
            var row in ctx.Source.ReadAsync("items_crackable", "item_id", ct).ConfigureAwait(false)
        )
        {
            var rewards = new JsonArray();

            foreach (
                var prize in row.Text("prizes")
                    .Split(
                        ';',
                        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                    )
            )
            {
                var parts = prize.Split(':');

                if (
                    !int.TryParse(parts[0], out var baseId)
                    || !bases.TryGetValue(baseId, out var reward)
                )
                    continue;

                var weight =
                    parts.Length > 1 && int.TryParse(parts[1], out var chance) ? chance : 100;

                rewards.Add(
                    new JsonObject { ["furni"] = reward.Name, ["weight"] = Math.Max(1, weight) }
                );
            }

            if (rewards.Count == 0)
                continue;

            var section = new JsonObject
            {
                ["target"] = Math.Max(1, row.Int("count", 1)),
                ["rewards"] = rewards,
            };

            if (row.Int("required_effect") > 0)
                section["requiredEffectId"] = row.Int("required_effect");

            crackables[row.Int("item_id")] = section;
        }

        return crackables;
    }

    private static ProductType TypeOf(string letter) =>
        letter.Trim().ToLowerInvariant() switch
        {
            "i" => ProductType.Wall,
            "e" => ProductType.Effect,
            "b" => ProductType.Badge,
            "r" => ProductType.Robot,
            "h" => ProductType.HabboClub,
            "p" => ProductType.Pet,
            _ => ProductType.Floor,
        };
}

/// <summary>A Morningstar <c>items_base</c> row.</summary>
internal sealed record BaseItem(
    int Id,
    string Name,
    int Sprite,
    ProductType Type,
    string Interaction,
    SourceRow Row
);
