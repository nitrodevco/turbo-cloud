using FluentAssertions;
using Microsoft.Data.Sqlite;
using Turbo.Database.Migrations;
using Turbo.Gamedata.Furniture;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The football gate (<c>docs/room-games.md</c>): a walk into it puts its kit's clothes on over
/// the player's look for this room only, the next takes them off, and nothing of it is saved.
/// It dressed whoever walked in in the whole look, for good, through the player grain.
/// </summary>
public sealed class FootballGateTests
{
    private const int AVATAR = 1;
    private const int PLAYER = 101;
    private const int GATE = 30;
    private const string OWN = "hr-100-61.hd-180-1.ch-210-66.lg-270-62.cc-260-62";
    private const string KIT = "hd-999-9.hr-999-9.ch-3030-92.lg-3023-92.sh-3068-92";
    private const string KITTED = "hr-100-61.hd-180-1.ch-3030-92.lg-3023-92.sh-3068-92";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(8, 8, avatarContexts: true);
    private readonly RoomPlayerAvatar _avatar;
    private readonly IRoomFloorItem _gate;
    private long _avatarNow;

    public FootballGateTests()
    {
        _avatar = _room.Enter(AVATAR, 1, 3, playerId: PLAYER);
        _gate = AddGate(GATE, 3, 3, customParams: "ca-cc-ch-lg-sh-wa");
    }

    private IRoomFloorItem AddGate(int id, int x, int y, string? customParams) =>
        _room.AddFloorItem(
            id,
            x,
            y,
            FurnitureClothingChangeLogic.LOGIC_NAME,
            className: "fball_gate",
            customParams: customParams,
            createLogic: (factory, ctx) => new FurnitureClothingChangeLogic(factory, ctx)
        );

    [Fact]
    public async Task A_walk_into_the_gate_puts_the_kits_clothes_on_and_the_next_takes_them_off()
    {
        await SaveLookAsync(OWN);
        await DressGateAsync(AvatarGenderType.Male, KIT);

        await WalkToAsync(3, 3);

        _avatar.Figure.Should().Be(KITTED, "the kit's clothes, their own head and hair");
        RoomSaw().Should().Equal(OWN, KITTED);
        _room.Harness.Fakes.Log.Of("SetFigureAsync").Should().BeEmpty("the kit is never saved");

        await WalkToAsync(5, 3);
        await WalkToAsync(3, 3);

        _avatar.Figure.Should().Be(OWN);
        RoomSaw().Should().Equal(OWN, KITTED, OWN);
    }

    // The parts a kit swaps are the definition's custom params alone; a list in the logic
    // dressed a furni that names none as a football gate.
    [Fact]
    public async Task The_set_types_come_from_the_definitions_custom_params()
    {
        var shirtOnly = AddGate(GATE + 1, 1, 7, customParams: "ch");
        var unnamed = AddGate(GATE + 2, 1, 5, customParams: null);

        await SaveLookAsync(OWN);
        await DressGateAsync(shirtOnly, AvatarGenderType.Male, KIT);
        await DressGateAsync(unnamed, AvatarGenderType.Male, KIT);

        await WalkToAsync(1, 5);

        _avatar.Figure.Should().Be(OWN, "a definition that names no set types swaps none");
        RoomSaw().Should().Equal(OWN);

        await WalkToAsync(1, 7);

        _avatar.Figure.Should().Be("hr-100-61.hd-180-1.lg-270-62.cc-260-62.ch-3030-92");
    }

    // The client's furniture_clothing_change names the logic, whatever the furni is called.
    [Fact]
    public void A_furni_of_the_clients_clothing_change_logic_gets_this_logic() =>
        FurnitureDrafts
            .LogicOf(
                ProductType.Floor,
                "my_changing_booth",
                "furniture_clothing_change",
                clientCategory: null,
                RoomObjectLogics
                    .In(typeof(FurnitureClothingChangeLogic).Assembly)
                    .Select(x => x.Key)
                    .ToHashSet(StringComparer.Ordinal)
            )
            .Should()
            .Be(FurnitureClothingChangeLogic.LOGIC_NAME);

    // A gate a hotel had on the default logic was a gate by its classname alone.
    [Fact]
    public void The_migration_gives_a_gate_on_the_default_logic_this_logic()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        DataMigrations.Exec(
            connection,
            "CREATE TABLE furniture_definitions (name TEXT, logic TEXT);"
                + "INSERT INTO furniture_definitions VALUES ('fball_gate', 'default_floor'), "
                + "('fball_gate*2', 'default_floor'), ('fball_gate2', 'default_floor'), "
                + "('fballXgate*1', 'default_floor'), ('fball_gate*3', 'gate');"
        );

        DataMigrations.Run(connection, new MapClothingChangeLogic(), up: true);

        Logics(connection)
            .Should()
            .Equal(
                "fballXgate*1=default_floor",
                "fball_gate=clothing_change",
                "fball_gate*2=clothing_change",
                "fball_gate*3=gate",
                "fball_gate2=default_floor"
            );

        DataMigrations.Run(connection, new MapClothingChangeLogic(), up: false);

        Logics(connection)
            .Should()
            .Equal(
                "fballXgate*1=default_floor",
                "fball_gate=default_floor",
                "fball_gate*2=default_floor",
                "fball_gate*3=gate",
                "fball_gate2=default_floor"
            );
    }

    private static List<string> Logics(SqliteConnection connection) =>
        DataMigrations.Column(
            connection,
            "SELECT name || '=' || logic FROM furniture_definitions ORDER BY name;"
        );

    [Fact]
    public async Task A_gate_with_no_kit_for_the_players_gender_changes_nothing()
    {
        await SaveLookAsync(OWN);
        await DressGateAsync(AvatarGenderType.Female, KIT);

        await WalkToAsync(3, 3);

        _avatar.Figure.Should().Be(OWN);
        RoomSaw().Should().Equal(OWN);
    }

    [Fact]
    public async Task A_look_saved_while_in_a_kit_is_the_one_worn_and_the_gate_dresses_them_anew()
    {
        const string SAVED = "hr-515-33.hd-600-1.ch-630-62.lg-695-62";

        await SaveLookAsync(OWN);
        await DressGateAsync(AvatarGenderType.Male, KIT);
        await WalkToAsync(3, 3);

        await SaveLookAsync(SAVED);

        _avatar.Figure.Should().Be(SAVED);

        await WalkToAsync(5, 3);
        await WalkToAsync(3, 3);

        _avatar.Figure.Should().Be("hr-515-33.hd-600-1.ch-3030-92.lg-3023-92.sh-3068-92");
    }

    /// <summary>The figures the room was told of, the saved look first.</summary>
    private List<string> RoomSaw() =>
        [.. _room.Harness.Fakes.SentToRoom<UserChangeMessageComposer>().Select(x => x.Figure)];

    private Task DressGateAsync(AvatarGenderType gender, string figure) =>
        DressGateAsync(_gate, gender, figure);

    private static Task DressGateAsync(
        IRoomFloorItem gate,
        AvatarGenderType gender,
        string figure
    ) =>
        gate.Logic.OnInteractAsync(
            ActionContext.CreateForSystem(1),
            new SetClothingChangeInteraction { Gender = gender, Figure = figure },
            Ct
        );

    /// <summary>The player's saved look reaches the room, as it does from the avatar editor.</summary>
    private Task SaveLookAsync(string figure) =>
        _room
            .Harness.Module<RoomAvatarModule>()
            .UpdateAvatarWithPlayerAsync(
                new PlayerSummarySnapshot
                {
                    PlayerId = PLAYER,
                    Name = "striker",
                    Motto = "",
                    Figure = figure,
                    Gender = AvatarGenderType.Male,
                    AchievementScore = 0,
                    BadgesRank = 0,
                    IsOnline = true,
                    CreatedAt = new DateTime(2025, 3, 4, 5, 6, 0, DateTimeKind.Utc),
                    LastUpdated = new DateTime(2026, 9, 30, 8, 0, 0, DateTimeKind.Utc),
                    RespectPoints = 0,
                    RespectsLeft = 0,
                    PetRespectsLeft = 0,
                    RespectReplenishesLeft = 0,
                },
                Ct
            );

    private async Task WalkToAsync(int x, int y)
    {
        (await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(_avatar), x, y, Ct))
            .Should()
            .BeTrue();

        for (var tick = 0; tick < 30 && _avatar.IsWalking; tick++)
        {
            _avatarNow += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_avatarNow, Ct);
        }
    }
}
