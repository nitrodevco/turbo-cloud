using FluentAssertions;
using Microsoft.Data.Sqlite;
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
/// How the HC Gate, the HC Room Hopper and the Costume Hopper get their logics, each registered
/// under its classname: a new definition through the gamedata import, which gives a classname's
/// own logic before its client category (the gate is a <c>gate</c>) or its client logic (the
/// hoppers are <c>furniture_random_teleport</c>, the Banzai teleporter's); one a hotel had
/// through <see cref="MapHopperAndClubGateLogic"/>; one of a Morningstar hotel by its
/// interaction type.
/// </summary>
public sealed class HopperAndClubGateLogicTests
{
    private static readonly IReadOnlySet<string> REGISTERED = RoomObjectLogics
        .In(typeof(FurnitureClubGateLogic).Assembly)
        .Select(x => x.Key)
        .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void Each_is_a_logic_the_server_registers_under_its_classname()
    {
        REGISTERED
            .Should()
            .Contain([
                FurnitureClubGateLogic.LOGIC_NAME,
                FurnitureClubHopperLogic.LOGIC_NAME,
                FurnitureCostumeHopperLogic.LOGIC_NAME,
            ]);
        FurnitureClubGateLogic.LOGIC_NAME.Should().Be("vip_gate");
        FurnitureClubHopperLogic.LOGIC_NAME.Should().Be("vip_hopper");
        FurnitureCostumeHopperLogic.LOGIC_NAME.Should().Be("hween12_costume_hopper");
    }

    [Theory]
    [InlineData("vip_gate", "furniture_multistate", "gate")]
    [InlineData("vip_hopper", "furniture_random_teleport", "other")]
    [InlineData("hween12_costume_hopper", "furniture_random_teleport", "other")]
    public void A_new_definition_from_the_gamedata_import_gets_its_own(
        string className,
        string clientLogic,
        string clientCategory
    ) =>
        FurnitureDrafts
            .LogicOf(ProductType.Floor, className, clientLogic, clientCategory, REGISTERED)
            .Should()
            .Be(className);

    [Theory]
    [InlineData("club_gate", "vip_gate")]
    [InlineData("club_hopper", "vip_hopper")]
    [InlineData("costume_hopper", "hween12_costume_hopper")]
    public void A_morningstar_interaction_maps_to_it(string interaction, string logic) =>
        InteractionLogic.For(interaction, ProductType.Floor, REGISTERED).Should().Be(logic);

    // A colour variant (name*N) is matched by the name before its *, as the import matches it;
    // a name that only starts the same, or whose _ stands for another character, is not.
    [Fact]
    public void The_migration_maps_existing_definitions_and_leaves_staff_choices()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE furniture_definitions (name TEXT, logic TEXT);"
                + "INSERT INTO furniture_definitions VALUES ('vip_gate', 'gate'), "
                + "('vip_gate*1', 'gate'), ('vip_gate2', 'gate'), ('vipXgate*1', 'gate'), "
                + "('vip_hopper', 'random_teleport'), ('vip_hopper*3', 'default_floor'), "
                + "('hween12_costume_hopper', 'default_floor'), "
                + "('country_gate', 'gate'), ('bb_rnd_tele', 'random_teleport'), "
                + "('hween12_costume_hopper*2', 'dice');"
        );

        DataMigrations.Run(connection, new MapHopperAndClubGateLogic(), up: true);

        Logics(connection)
            .Should()
            .Equal(
                "bb_rnd_tele=random_teleport",
                "country_gate=gate",
                "hween12_costume_hopper=hween12_costume_hopper",
                "hween12_costume_hopper*2=dice",
                "vipXgate*1=gate",
                "vip_gate=vip_gate",
                "vip_gate*1=vip_gate",
                "vip_gate2=gate",
                "vip_hopper=vip_hopper",
                "vip_hopper*3=vip_hopper"
            );

        DataMigrations.Run(connection, new MapHopperAndClubGateLogic(), up: false);

        // Down cannot tell a hopper that was on random_teleport from one on the default: both
        // go back to the default.
        Logics(connection)
            .Should()
            .Equal(
                "bb_rnd_tele=random_teleport",
                "country_gate=gate",
                "hween12_costume_hopper=default_floor",
                "hween12_costume_hopper*2=dice",
                "vipXgate*1=gate",
                "vip_gate=gate",
                "vip_gate*1=gate",
                "vip_gate2=gate",
                "vip_hopper=default_floor",
                "vip_hopper*3=default_floor"
            );
    }

    private static List<string> Logics(SqliteConnection connection) =>
        DataMigrations.Column(
            connection,
            "SELECT name || '=' || logic FROM furniture_definitions ORDER BY name;"
        );
}
