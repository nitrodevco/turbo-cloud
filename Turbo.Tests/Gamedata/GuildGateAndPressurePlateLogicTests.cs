using FluentAssertions;
using Microsoft.Data.Sqlite;
using Turbo.Database.Furniture;
using Turbo.Database.Migrations;
using Turbo.Gamedata.Furniture;
using Turbo.Import.Morningstar.Formats;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Guilds;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// How the group gate and the pressure, ring and arrow plates get their logics: a new definition
/// through the gamedata import (the gate by its classname, ahead of its client logic
/// <c>guild_customized</c>, which nobody could open; the plates by
/// <see cref="StockFurnitureLogics"/>); one a hotel had through
/// <see cref="MapGuildGateAndPressurePlateLogics"/>; one of a Morningstar hotel by its interaction
/// type.
/// </summary>
public sealed class GuildGateAndPressurePlateLogicTests
{
    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureGuildGateLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void A_new_group_gate_gets_its_own_and_is_bought_for_a_group()
    {
        var logic = FurnitureDrafts.LogicOf(
            ProductType.Floor,
            "gld_gate",
            "furniture_guild_customized",
            "gate",
            REGISTERED
        );

        logic.Should().Be(GuildFurnitureLogicNames.GATE);
        GuildFurnitureLogicNames.IsGuildFurniture(logic).Should().BeTrue();
    }

    [Theory]
    [InlineData("wf_pressureplate")]
    [InlineData("wf_ringplate")]
    [InlineData("wf_arrowplate")]
    [InlineData("wf_arrowplate_8dir")]
    public void A_new_plate_gets_the_one_plate_logic(string className)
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
            .Be(FurniturePressurePlateLogic.LOGIC_NAME);
        REGISTERED.Should().Contain(FurniturePressurePlateLogic.LOGIC_NAME);
    }

    [Theory]
    [InlineData("guild_gate", GuildFurnitureLogicNames.GATE)]
    [InlineData("guild_furni", GuildFurnitureLogicNames.CUSTOMIZED)]
    [InlineData("pressureplate", FurniturePressurePlateLogic.LOGIC_NAME)]
    public void A_morningstar_interaction_maps_to_it(string interaction, string logic) =>
        InteractionLogic.For(interaction, ProductType.Floor, REGISTERED).Should().Be(logic);

    // A colour variant (name*N) is matched by the name before its *; a name that only starts the
    // same, or whose _ stands for another character, is not.
    [Fact]
    public void The_migration_maps_existing_definitions_and_leaves_staff_choices()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE furniture_definitions (name TEXT, logic TEXT);"
                + "INSERT INTO furniture_definitions VALUES ('gld_gate', 'gate'), "
                + "('gld_gate*1', 'guild_customized'), ('gld_gate*2', 'default_floor'), "
                + "('gld_gate*3', 'dice'), ('gldXgate*1', 'gate'), ('gld_wall', 'guild_customized'), "
                + "('wf_arrowplate', 'default_floor'), ('wf_arrowplate_8dir', 'default_floor'), "
                + "('wf_pressureplate', 'default_floor'), ('wf_ringplate', 'wf_ringplate'), "
                + "('wf_ringplate*1', 'gate'), ('wf_ringplate2', 'default_floor');"
        );

        DataMigrations.Run(connection, new MapGuildGateAndPressurePlateLogics(), up: true);
        DataMigrations.Run(connection, new MapGuildGateAndPressurePlateLogics(), up: true);

        Logics(connection)
            .Should()
            .Equal(
                "gldXgate*1=gate",
                "gld_gate=gld_gate",
                "gld_gate*1=gld_gate",
                "gld_gate*2=gld_gate",
                "gld_gate*3=dice",
                "gld_wall=guild_customized",
                "wf_arrowplate=pressure_plate",
                "wf_arrowplate_8dir=pressure_plate",
                "wf_pressureplate=pressure_plate",
                "wf_ringplate=pressure_plate",
                "wf_ringplate*1=gate",
                "wf_ringplate2=default_floor"
            );

        DataMigrations.Run(connection, new MapGuildGateAndPressurePlateLogics(), up: false);

        Logics(connection)
            .Should()
            .Equal(
                "gldXgate*1=gate",
                "gld_gate=gate",
                "gld_gate*1=gate",
                "gld_gate*2=gate",
                "gld_gate*3=dice",
                "gld_wall=guild_customized",
                "wf_arrowplate=default_floor",
                "wf_arrowplate_8dir=default_floor",
                "wf_pressureplate=default_floor",
                "wf_ringplate=default_floor",
                "wf_ringplate*1=gate",
                "wf_ringplate2=default_floor"
            );
    }

    private static List<string> Logics(SqliteConnection connection) =>
        DataMigrations.Column(
            connection,
            "SELECT name || '=' || logic FROM furniture_definitions ORDER BY name;"
        );
}
