using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Database.Entities.Furniture;
using Turbo.Gamedata;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Habbo;
using Turbo.Primitives.Furniture.Enums;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// Habbo's furnidata read where it is: each item found by kind and classname and parsed for whoever
/// asks, and a definition compared with it field by field without writing either out.
/// </summary>
public sealed class HabboFurnitureListTests
{
    private const string FILE = """
        {
          "version": { "roomitemtypes": 1 },
          "roomitemtypes": {
            "count": [ 1, { "furnitype": [] } ],
            "furnitype": [
              { "id": 1, "classname": "chair", "revision": 7, "partcolors": { "color": [ "#fff", "#000" ] }, "name": "Chaise \u00e9l\u00e9gante {]" },
              { "id": 2, "revision": "61856", "nested": { "classname": "not_me", "revision": 9 }, "classname": "lamp*2" },
              { "id": 3, "classname": null, "revision": 1 },
              { "id": 4, "revision": 1 },
              null
            ]
          },
          "wallitemtypes": { "furnitype": [ { "id": 5, "classname": "chair", "revision": null } ] }
        }
        """;

    private static readonly HabboFurnitureList LIST = HabboFurnitureList.Read(
        GamedataBytes.Compress(Encoding.UTF8.GetBytes(FILE))
    );

    [Fact]
    public void each_item_is_found_by_its_kind_and_classname_as_habbo_wrote_it()
    {
        var chair = LIST.Find(ProductType.Floor, "chair")!;

        chair["id"]!.GetValue<int>().Should().Be(1);
        chair["name"]!.GetValue<string>().Should().Be("Chaise élégante {]");
        chair["partcolors"]!["color"]!.AsArray().Should().HaveCount(2);
        LIST.Find(ProductType.Floor, "lamp*2")!["id"]!.GetValue<int>().Should().Be(2);
        LIST.Find(ProductType.Wall, "chair")!["id"]!.GetValue<int>().Should().Be(5);
        LIST.Find(ProductType.Wall, "lamp*2").Should().BeNull();
        LIST.Contains(ProductType.Floor, "not_me").Should().BeFalse();
        LIST.Items.Should().HaveCount(3);
        LIST.Revisions.Should().Equal(("chair", 7), ("lamp*2", 61856), ("chair", 0));
    }

    [Fact]
    public void an_item_is_the_callers_own_so_changing_it_changes_nobody_elses()
    {
        LIST.Find(ProductType.Floor, "chair")!["name"] = "Ours";

        LIST.Find(ProductType.Floor, "chair")!["name"]!
            .GetValue<string>()
            .Should()
            .Be("Chaise élégante {]");
    }

    [Fact]
    public void a_definition_holds_a_value_exactly_when_its_column_would_read_back_the_same()
    {
        var blank = FurnitureRecords.Blank(ProductType.Floor, 1, "chair", "default_floor");
        var full = FurnitureRecords.Blank(ProductType.Floor, 2, "lamp", "default_floor");

        full.PublicName = "1";
        full.Revision = 1;
        full.Width = 1;
        full.StackHeight = 1.00004;
        full.CanWalk = true;
        full.TotalStates = 1;
        full.PartColors = ["1", "2"];
        full.Directions = [0, 2];

        JsonNode?[] values =
        [
            null,
            JsonNode.Parse("0"),
            JsonNode.Parse("1"),
            JsonNode.Parse("1.0"),
            JsonNode.Parse("1.00001"),
            JsonNode.Parse("\"1\""),
            JsonNode.Parse("\"\""),
            JsonNode.Parse("true"),
            JsonNode.Parse("false"),
            JsonNode.Parse("[]"),
            JsonNode.Parse("[ 2, 0 ]"),
            JsonNode.Parse("[ \"1\", \"2\" ]"),
            JsonNode.Parse("{ \"color\": [ \"1\", \"2\" ] }"),
            JsonValue.Create(1),
        ];
        var compared = 0;

        foreach (var definition in new FurnitureDefinitionEntity[] { blank, full })
        foreach (var field in FurnitureFields.All)
        foreach (var value in values)
        {
            JsonNode? normalized;

            try
            {
                normalized = field.Normalize(value);
            }
            catch (ArgumentException)
            {
                // Not a value of the field's kind: neither way takes it.
                var holds = () => field.Holds(definition, value);

                holds.Should().Throw<ArgumentException>();

                continue;
            }

            field
                .Holds(definition, value)
                .Should()
                .Be(
                    FurnitureField.Same(normalized, field.Read(definition)),
                    "{0} is {1}, given {2}",
                    field.Key,
                    FurnitureField.Text(field.Read(definition)),
                    FurnitureField.Text(value)
                );
            compared++;
        }

        compared.Should().BeGreaterThan(200);
    }
}
