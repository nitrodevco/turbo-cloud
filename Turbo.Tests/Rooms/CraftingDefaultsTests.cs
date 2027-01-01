using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Database.Furniture.Defaults;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Habbo's crafting tables as the furni library knows them: by classname, or by the client logic
/// their asset names, each with the recipes the table logic reads.
/// </summary>
public sealed class CraftingDefaultsTests
{
    private static readonly JsonSerializerOptions JSON = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("ranch_c26_workbench", null)]
    [InlineData("tokyo_c18_craftbot", "furniture_multistate")]
    [InlineData("a_hotels_own_table", "furniture_crafting_gizmo")]
    public void A_crafting_table_gets_the_crafting_logic(string className, string? clientLogic) =>
        NewDefinitions
            .LogicOf(className, clientLogic, "other", NewDefinitions.FloorLogics)
            .Should()
            .Be(FurnitureBehaviours.CRAFTING);

    /// <summary>A table the furni library puts on the crafting logic arrives with Habbo's recipes; a hotel's own are kept.</summary>
    [Fact]
    public void A_table_given_the_crafting_logic_gets_its_recipes_once()
    {
        var table = FurnitureRecords.Blank(
            ProductType.Floor,
            0,
            "ranch_c26_workbench",
            FurnitureBehaviours.CRAFTING
        );

        FurnitureBehaviourApplier.Apply(table, FurnitureBehaviourSet.BuiltIn).Should().BeTrue();

        var given = table.ExtraData;

        JsonNode.Parse(given!)![CraftingData.SECTION]!["recipes"]!.AsArray().Should().HaveCount(21);

        table.ExtraData = """{"crafting":{"recipes":[]}}""";
        FurnitureBehaviourApplier.Apply(table, FurnitureBehaviourSet.BuiltIn).Should().BeFalse();
        table.ExtraData.Should().Be("""{"crafting":{"recipes":[]}}""");
    }

    [Fact]
    public void Every_stock_table_holds_recipes_the_logic_can_read()
    {
        var tables = FurnitureBehaviours.CraftingByName.ToDictionary(
            x => x.Key,
            x => JsonSerializer.Deserialize<CraftingData>(x.Value, JSON)!
        );

        tables.Should().HaveCount(FurnitureCraftingDefaults.Entries.Length).And.HaveCount(53);
        tables.Values.Sum(x => x.Recipes.Length).Should().Be(767);

        foreach (var (table, data) in tables)
        {
            data.Recipes.Should().NotBeEmpty(table);
            // The client asks for a recipe by its code.
            data.Recipes.Select(x => x.Code).Should().OnlyHaveUniqueItems(table);
            data.Recipes.Should()
                .OnlyContain(
                    x =>
                        x.Code.Length > 0
                        && x.Product == x.Code
                        && !x.Secret
                        && !x.Ingredients.IsEmpty
                        && x.Ingredients.All(y => y.Furni.Length > 0 && y.Amount >= 1),
                    table
                );
        }

        var workbench = tables["ranch_c26_workbench"]
            .Recipes.Single(x => x.Code == "ranch_c26_plot");

        workbench
            .Ingredients.Should()
            .Equal(new CraftingIngredientData { Furni = "ranch_c26_plotsmall", Amount = 2 });
        workbench.Achievement.Should().BeNull();
        // "For making %limit% items with a Trashbot Jr. crafting table" (badge_desc_ACH_Suncity1).
        tables["suncity_c19_trashboy"]
            .Recipes.Should()
            .OnlyContain(x => x.Achievement == "Suncity");
    }
}
