using FluentAssertions;
using Microsoft.Data.Sqlite;
using Turbo.Database.Furniture;
using Turbo.Database.Migrations;
using Turbo.Gamedata.Furniture;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// How the furni whose height follows their state get their logic: a new definition through the
/// gamedata import (by the client's logic, or by <see cref="StockFurnitureLogics"/> where the
/// client knows it only as multistate); one a hotel had through <see cref="MapMultiHeightLogic"/>.
/// </summary>
public sealed class MultiHeightLogicTests
{
    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureMultiHeightLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    [Theory]
    [InlineData("eleblock1", "furniture_multiheight", MultiHeightFurniture.LOGIC_NAME)]
    [InlineData("a_later_platform", "furniture_multiheight", MultiHeightFurniture.LOGIC_NAME)]
    [InlineData("hs_stage_blue", "furniture_multistate", MultiHeightFurniture.LOGIC_NAME)]
    [InlineData("hs_stage_green", "furniture_multistate", DefaultFurnitureLogic.FLOOR)]
    [InlineData("bc_block_1_recolorable", "furniture_recolorable", RecolorableData.LOGIC_NAME)]
    public void A_new_definition_gets_its_logic(string className, string clientLogic, string logic)
    {
        var resolved = FurnitureDrafts.LogicOf(
            ProductType.Floor,
            className,
            clientLogic,
            "other",
            REGISTERED
        );

        FurnitureBehaviourApplier
            .LogicOf(ProductType.Floor, className, resolved)
            .Should()
            .Be(logic);
    }

    [Fact]
    public void The_migration_maps_existing_definitions_and_leaves_staff_choices()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE furniture_definitions (name TEXT, logic TEXT);"
                + "INSERT INTO furniture_definitions VALUES ('bc_block_1*5', 'default_floor'), "
                + "('bc_block_1_recolorable', 'default_floor'), ('eleblock1', 'default_floor'), "
                + "('eleblock10', 'default_floor'), ('hsXstage_blue', 'default_floor'), "
                + "('hs_stage_blue', 'default_floor'), ('hs_stage_pink', 'dice'), "
                + "('purablk_c16_eleblock*10', 'default_floor');"
        );

        DataMigrations.Run(connection, new MapMultiHeightLogic(), up: true);
        DataMigrations.Run(connection, new MapMultiHeightLogic(), up: true);

        Logics(connection)
            .Should()
            .Equal(
                "bc_block_1*5=furniture_multiheight",
                "bc_block_1_recolorable=default_floor",
                "eleblock1=furniture_multiheight",
                "eleblock10=default_floor",
                "hsXstage_blue=default_floor",
                "hs_stage_blue=furniture_multiheight",
                "hs_stage_pink=dice",
                "purablk_c16_eleblock*10=furniture_multiheight"
            );

        DataMigrations.Run(connection, new MapMultiHeightLogic(), up: false);

        Logics(connection)
            .Should()
            .Equal(
                "bc_block_1*5=default_floor",
                "bc_block_1_recolorable=default_floor",
                "eleblock1=default_floor",
                "eleblock10=default_floor",
                "hsXstage_blue=default_floor",
                "hs_stage_blue=default_floor",
                "hs_stage_pink=dice",
                "purablk_c16_eleblock*10=default_floor"
            );
    }

    private static List<string> Logics(SqliteConnection connection) =>
        DataMigrations.Column(
            connection,
            "SELECT name || '=' || logic FROM furniture_definitions ORDER BY name;"
        );
}
