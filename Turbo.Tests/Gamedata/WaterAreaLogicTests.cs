using FluentAssertions;
using Microsoft.Data.Sqlite;
using Turbo.Database.Furniture;
using Turbo.Database.Migrations;
using Turbo.Gamedata.Furniture;
using Turbo.Import.Morningstar.Formats;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// How the water furni get the water's logic: a new definition through the gamedata import, by
/// <see cref="StockFurnitureLogics"/> (the client knows them only as multistate) or a Morningstar
/// hotel's <c>water</c>; one a hotel had through <see cref="MapWaterAreaLogic"/>. They were a list
/// of classnames in the room settings, which held four of the fifteen.
/// </summary>
public sealed class WaterAreaLogicTests
{
    private const string WATER = "furniture_water_area";

    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureWaterAreaLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    // Every furni whose visualization is furniture_water_area.
    [Theory]
    [InlineData("bw_water_1")]
    [InlineData("bw_water_2")]
    [InlineData("bw_nt_water_2")]
    [InlineData("dream_c24_waterfloor")]
    [InlineData("hween10_pond")]
    [InlineData("hween_c15_sdwater")]
    [InlineData("jp_c22_water")]
    [InlineData("jungle_c16_watertile")]
    [InlineData("seaside_c26_rainbowwater")]
    [InlineData("stackable_water")]
    [InlineData("stellar_c23_galaxywater")]
    [InlineData("sunsetcafe_c20_shallow")]
    [InlineData("thai_c21_crystalwater")]
    [InlineData("val13_water")]
    [InlineData("val15_water")]
    public void A_new_water_definition_gets_its_logic(string className)
    {
        var resolved = FurnitureDrafts.LogicOf(
            ProductType.Floor,
            className,
            "furniture_multistate",
            "other",
            REGISTERED
        );

        FurnitureBehaviourApplier
            .LogicOf(ProductType.Floor, className, resolved)
            .Should()
            .Be(WATER);
    }

    [Fact]
    public void A_morningstar_water_maps_to_it() =>
        InteractionLogic.For("water", ProductType.Floor, REGISTERED).Should().Be(WATER);

    [Fact]
    public void The_migration_maps_existing_definitions_and_leaves_staff_choices()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE furniture_definitions (name TEXT, logic TEXT);"
                + "INSERT INTO furniture_definitions VALUES ('bw_water_1', 'default_floor'), "
                + "('thai_c21_crystalwater', 'default_floor'), ('val15_water*2', 'default_floor'), "
                + "('bwXwater_1', 'default_floor'), ('hween10_pond', 'dice'), "
                + "('bw_water_10', 'default_floor');"
        );

        DataMigrations.Run(connection, new MapWaterAreaLogic(), up: true);
        DataMigrations.Run(connection, new MapWaterAreaLogic(), up: true);

        Logics(connection)
            .Should()
            .Equal(
                "bwXwater_1=default_floor",
                "bw_water_1=furniture_water_area",
                "bw_water_10=default_floor",
                "hween10_pond=dice",
                "thai_c21_crystalwater=furniture_water_area",
                "val15_water*2=furniture_water_area"
            );

        DataMigrations.Run(connection, new MapWaterAreaLogic(), up: false);

        Logics(connection)
            .Should()
            .Equal(
                "bwXwater_1=default_floor",
                "bw_water_1=default_floor",
                "bw_water_10=default_floor",
                "hween10_pond=dice",
                "thai_c21_crystalwater=default_floor",
                "val15_water*2=default_floor"
            );
    }

    private static List<string> Logics(SqliteConnection connection) =>
        DataMigrations.Column(
            connection,
            "SELECT name || '=' || logic FROM furniture_definitions ORDER BY name;"
        );
}
