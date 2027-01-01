using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Database.Entities.Furniture;
using Turbo.Gamedata.Furniture;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// FurnitureData.json is written as Habbo writes it: each item's fields in Habbo's order for its
/// kind, colours left out of an item without, and the offers stamped from the catalog.
/// </summary>
public sealed class FurnitureDataWriterTests
{
    private static readonly string[] FLOOR_KEYS =
    [
        "id",
        "classname",
        "revision",
        "category",
        "defaultdir",
        "xdim",
        "ydim",
        "partcolors",
        "name",
        "description",
        "adurl",
        "offerid",
        "buyout",
        "rentofferid",
        "rentbuyout",
        "bc",
        "excludeddynamic",
        "bcofferid",
        "customparams",
        "specialtype",
        "canstandon",
        "cansiton",
        "canlayon",
        "canputstuffon",
        "height",
        "furniline",
        "environment",
        "rare",
        "tradeable",
        "recyclable",
    ];

    private static readonly string[] WALL_KEYS =
    [
        "id",
        "classname",
        "revision",
        "category",
        "name",
        "description",
        "adurl",
        "specialtype",
        "furniline",
        "environment",
        "rare",
        "tradeable",
        "recyclable",
        "offerid",
        "buyout",
        "rentofferid",
        "rentbuyout",
        "bc",
        "excludeddynamic",
        "bcofferid",
    ];

    [Fact]
    public async Task items_have_habbos_fields_in_habbos_order_for_their_kind()
    {
        var floor = Definition(1, "chair", ProductType.Floor);
        var wall = Definition(2, "poster", ProductType.Wall);

        floor.PartColors = ["#ffffff", "#F7EBBC"];

        var file = JsonNode.Parse(await WriteAsync([floor], [wall]))!;

        Keys(file["roomitemtypes"]!["furnitype"]![0]!).Should().Equal(FLOOR_KEYS);
        Keys(file["wallitemtypes"]!["furnitype"]![0]!).Should().Equal(WALL_KEYS);
    }

    [Fact]
    public void an_item_without_colours_has_no_partcolors_and_one_without_a_name_shows_its_classname()
    {
        var floor = Definition(1, "chair", ProductType.Floor);

        var item = Item(floor, Stamps(), Stamps());

        item.ContainsKey("partcolors").Should().BeFalse();
        item["name"]!.GetValue<string>().Should().Be("chair");
    }

    [Fact]
    public void only_a_teleporter_is_marked_as_one_the_client_may_offer_to_relink()
    {
        var teleporter = Definition(1, "door", ProductType.Floor);
        var chair = Definition(2, "chair", ProductType.Floor);

        teleporter.Logic = TeleportFurniture.LOGIC_NAME;

        var item = Item(teleporter, Stamps(), Stamps());

        Keys(item).Should().EndWith("canrelink");
        item["canrelink"]!.GetValue<bool>().Should().BeTrue();
        Item(chair, Stamps(), Stamps()).ContainsKey("canrelink").Should().BeFalse();
    }

    [Fact]
    public void the_offers_say_whether_each_catalog_sells_it()
    {
        var regular = Definition(1, "regular", ProductType.Floor, id: 10);
        var buildersClub = Definition(2, "builders", ProductType.Floor, id: 11);
        var neither = Definition(3, "neither", ProductType.Floor, id: 12);

        var offers = Stamps((10, 500));
        var buildersClubOffers = Stamps((11, 600));

        var regularItem = Item(regular, offers, buildersClubOffers);
        var buildersClubItem = Item(buildersClub, offers, buildersClubOffers);
        var neitherItem = Item(neither, offers, buildersClubOffers);

        Offers(regularItem).Should().Be((500, true, -1, false));
        Offers(buildersClubItem).Should().Be((-1, false, 600, true));
        Offers(neitherItem).Should().Be((-1, false, -1, false));
        neitherItem["rentofferid"]!.GetValue<int>().Should().Be(-1);
    }

    [Fact]
    public async Task texts_are_written_as_they_are()
    {
        var floor = Definition(1, "chair", ProductType.Floor);

        floor.PublicName = "Habbo's Café";

        (await WriteAsync([floor], [])).Should().Contain("Habbo's Café");
    }

    [Fact]
    public async Task every_field_is_written_as_it_is_read()
    {
        var floor = Definition(1, "chair", ProductType.Floor);

        floor.PublicName = "Chair";
        floor.Description = "Sit \"here\"";
        floor.PartColors = ["#ffffff", "0"];
        floor.Directions = [0, 2];
        floor.StackHeight = 1.11254;
        floor.TotalStates = 3;

        using var stream = new MemoryStream();

        await using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();

            foreach (var field in FurnitureFields.All)
            {
                writer.WritePropertyName(field.Key);
                field.WriteTo(writer, floor);
            }

            writer.WriteEndObject();
        }

        var written = JsonNode.Parse(stream.ToArray())!.AsObject();

        foreach (var field in FurnitureFields.All)
            FurnitureField
                .Text(written[field.Key])
                .Should()
                .Be(FurnitureField.Text(field.Read(floor)), field.Key);
    }

    [Fact]
    public async Task the_file_is_written_as_the_definitions_are_read_and_holds_none_of_them()
    {
        const int COUNT = 5000;
        var chair = Definition(1, "chair", ProductType.Floor);

        chair.PublicName = "Chair";

        // Read from the database one at a time: here the same one, so only the writing is counted.
        async IAsyncEnumerable<FurnitureDefinitionEntity> ReadAsync()
        {
            for (var i = 0; i < COUNT; i++)
                yield return chair;

            await Task.CompletedTask;
        }

        async Task<(int Length, long Allocated)> MeasureAsync(int sizeHint)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var (content, count) = await FurnitureDataWriter.WriteAsync(
                ReadAsync(),
                AsyncEnumerable.Empty<FurnitureDefinitionEntity>(),
                Stamps(),
                Stamps(),
                sizeHint,
                TestContext.Current.CancellationToken
            );

            count.Should().Be(COUNT);

            return (content.Length, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        var (length, _) = await MeasureAsync(0);
        var (_, allocated) = await MeasureAsync(length + 1024);

        // The file itself and little more: held as JSON first, the items took ten times its size.
        allocated.Should().BeLessThan(length * 2L);
    }

    private static (int, bool, int, bool) Offers(JsonObject item) =>
        (
            item["offerid"]!.GetValue<int>(),
            item["buyout"]!.GetValue<bool>(),
            item["bcofferid"]!.GetValue<int>(),
            item["bc"]!.GetValue<bool>()
        );

    private static Dictionary<int, int> Stamps(params (int Definition, int Offer)[] stamps) =>
        stamps.ToDictionary(x => x.Definition, x => x.Offer);

    private static JsonObject Item(
        FurnitureDefinitionEntity definition,
        Dictionary<int, int> offers,
        Dictionary<int, int> buildersClubOffers
    ) =>
        JsonNode
            .Parse(FurnitureDataWriter.Item(definition, offers, buildersClubOffers))!
            .AsObject();

    private static async Task<string> WriteAsync(
        FurnitureDefinitionEntity[] floor,
        FurnitureDefinitionEntity[] wall
    )
    {
        var (content, count) = await FurnitureDataWriter.WriteAsync(
            floor.ToAsyncEnumerable(),
            wall.ToAsyncEnumerable(),
            Stamps(),
            Stamps(),
            0,
            TestContext.Current.CancellationToken
        );

        count.Should().Be(floor.Length + wall.Length);

        return Encoding.UTF8.GetString(content.Span);
    }

    private static List<string> Keys(JsonNode item) => [.. item.AsObject().Select(x => x.Key)];

    private static FurnitureDefinitionEntity Definition(
        int spriteId,
        string name,
        ProductType type,
        int id = 0
    ) =>
        new()
        {
            Id = id,
            SpriteId = spriteId,
            Name = name,
            ProductType = type,
            FurniCategory = FurnitureCategory.Default,
            Logic = "default_floor",
            Width = 1,
            Length = 1,
            StackHeight = 1,
            CanStack = true,
            CanWalk = false,
            CanSit = false,
            CanLay = false,
            CanRecycle = true,
            CanTrade = true,
            CanGroup = true,
            CanSell = true,
        };
}
