using FluentAssertions;
using Microsoft.Data.Sqlite;
using Turbo.Database.Furniture;
using Turbo.Database.Migrations;
using Turbo.Gamedata.Furniture;
using Turbo.Import.Morningstar.Formats;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// How the furni that float get their logic: a new definition through the gamedata import, by
/// <see cref="StockFurnitureLogics"/> (the client knows them only as multistate) or a Morningstar
/// hotel's <c>water_item</c>; one a hotel had through <see cref="MapFloatingLogic"/>.
/// </summary>
public sealed class FloatingLogicTests
{
    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureFloatingLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    [Theory]
    [InlineData("bw_boat", FloatingFurniture.LOGIC_NAME)]
    [InlineData("habbo25_c25_paddleboat2", FloatingFurniture.LOGIC_NAME)]
    [InlineData("val13_gond_mid2", FloatingFurniture.LOGIC_NAME)]
    [InlineData("jungle_c16_bridgemid", DefaultFurnitureLogic.FLOOR)]
    [InlineData("seaside_c26_octopus", DefaultFurnitureLogic.FLOOR)]
    public void A_new_definition_gets_its_logic(string className, string logic)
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
            .Be(logic);
    }

    [Fact]
    public void A_morningstar_water_item_maps_to_it() =>
        InteractionLogic
            .For("water_item", ProductType.Floor, REGISTERED)
            .Should()
            .Be(FloatingFurniture.LOGIC_NAME);

    [Fact]
    public void The_migration_maps_existing_definitions_and_leaves_staff_choices()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE furniture_definitions (name TEXT, logic TEXT);"
                + "INSERT INTO furniture_definitions VALUES ('bw_boat', 'default_floor'), "
                + "('bw_boat_g', 'default_floor'), ('bwXboat', 'default_floor'), "
                + "('bw_chair*2', 'default_floor'), ('bw_chair2', 'default_floor'), "
                + "('val13_gond_post', 'dice'), ('val13_water', 'default_floor');"
        );

        DataMigrations.Run(connection, new MapFloatingLogic(), up: true);
        DataMigrations.Run(connection, new MapFloatingLogic(), up: true);

        Logics(connection)
            .Should()
            .Equal(
                "bwXboat=default_floor",
                "bw_boat=floating",
                "bw_boat_g=floating",
                "bw_chair*2=floating",
                "bw_chair2=default_floor",
                "val13_gond_post=dice",
                "val13_water=default_floor"
            );

        DataMigrations.Run(connection, new MapFloatingLogic(), up: false);

        Logics(connection)
            .Should()
            .Equal(
                "bwXboat=default_floor",
                "bw_boat=default_floor",
                "bw_boat_g=default_floor",
                "bw_chair*2=default_floor",
                "bw_chair2=default_floor",
                "val13_gond_post=dice",
                "val13_water=default_floor"
            );
    }

    private static List<string> Logics(SqliteConnection connection) =>
        DataMigrations.Column(
            connection,
            "SELECT name || '=' || logic FROM furniture_definitions ORDER BY name;"
        );
}
