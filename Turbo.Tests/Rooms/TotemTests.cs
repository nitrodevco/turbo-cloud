using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Inventory.Grains;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A totem: legs (<c>totem_leg</c>), a head on them (<c>totem_head</c>) in their colour, and a
/// planet on top (<c>totem_planet</c>) whose owner gets an avatar effect from it in one of the
/// combinations its furni data lists, <c>(legs,head,planet=effect)</c>. The Jungle Totem is the
/// same furni with combinations of its own.
/// </summary>
public sealed class TotemTests
{
    private const int LEGS = 70;
    private const int HEAD = 71;
    private const int PLANET = 72;
    private const int BOX = 7;

    private const string TOTEM = "(2,5,2=23),(7,10,0=24),(9,12,1=25),(10,9,2=26)";
    private const string JUNGLE_TOTEM = "(1,4,0=244),(6,9,1=243),(11,14,2=242),(10,9,2=245)";

    /// <summary>The player every furni of a <see cref="WiredRoom"/> belongs to.</summary>
    private const int OWNER_AVATAR = 1;
    private const int OWNER = 1;
    private const int GUEST_AVATAR = 2;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10);

    public TotemTests()
    {
        _room.Enter(OWNER_AVATAR, 5, 5, playerId: OWNER);
        _room.Enter(GUEST_AVATAR, 6, 5);
        Owns();
    }

    [Fact]
    public async Task A_use_turns_the_head_into_the_next_animal_in_the_colour_of_the_legs()
    {
        AddLegs(state: 6);
        AddHead(state: 5);

        await UseAsync(OWNER_AVATAR, HEAD);
        await UseAsync(OWNER_AVATAR, HEAD);
        await UseAsync(OWNER_AVATAR, HEAD);

        // Yellow: the troll's 5, the snake's 9, the bird's 13.
        StatesShown(HEAD).Should().Equal("9", "13", "5");
    }

    [Fact]
    public async Task A_head_without_legs_has_no_colour()
    {
        AddHead(state: 0);

        await UseAsync(OWNER_AVATAR, HEAD);
        await UseAsync(OWNER_AVATAR, HEAD);
        await UseAsync(OWNER_AVATAR, HEAD);

        StatesShown(HEAD).Should().Equal("1", "2", "0");
    }

    [Fact]
    public async Task The_head_takes_the_colour_of_the_legs_as_they_change()
    {
        AddLegs(state: 2);
        AddHead(state: 9);

        for (var use = 0; use < 4; use++)
            await UseAsync(OWNER_AVATAR, LEGS);

        StatesShown(LEGS).Should().Equal("3", "4", "5", "6");
        StatesShown(HEAD).Should().Equal(["10", "7", "8", "9"], "it stays the snake it is");
    }

    [Fact]
    public async Task A_head_moved_onto_legs_is_coloured_and_off_them_is_plain_again()
    {
        AddLegs(state: 3);
        AddHead(state: 2, x: 5);

        await MoveAsync(HEAD, 3, 3, z: 100);
        await MoveAsync(HEAD, 5, 3, z: 0);

        StatesShown(HEAD).Should().Equal("14", "2");
    }

    [Fact]
    public async Task Legs_moved_or_picked_up_from_under_a_head_take_their_colour_along()
    {
        AddLegs(state: 3);
        AddHead(state: 14);

        await MoveAsync(LEGS, 5, 3, z: 0);
        StatesShown(HEAD).Should().Equal("2");

        await MoveAsync(LEGS, 3, 3, z: 0);
        StatesShown(HEAD).Should().Equal("2", "14");

        await _room
            .Harness.Module<RoomObjectModule>()
            .RemoveObjectAsync(_room.ContextFor(OWNER_AVATAR), _room.FloorItem(LEGS), Ct);
        StatesShown(HEAD).Should().Equal("2", "14", "2");
    }

    [Fact]
    public async Task A_head_placed_on_legs_comes_into_the_room_in_their_colour()
    {
        AddLegs(state: 3);
        AddHead(state: 14, x: 5);
        var head = _room.FloorItem(HEAD);
        var player = _room.ContextFor(OWNER_AVATAR);
        await _room.Harness.Module<RoomObjectModule>().RemoveObjectAsync(player, head, Ct);

        await _room
            .Harness.Module<RoomFurniModule>()
            .PlaceFloorItemAsync(player, head, 5, 3, Rotation.North, Ct);
        await _room.Harness.Module<RoomObjectModule>().RemoveObjectAsync(player, head, Ct);
        await _room
            .Harness.Module<RoomFurniModule>()
            .PlaceFloorItemAsync(player, head, 3, 3, Rotation.North, Ct);

        _room
            .Harness.Fakes.SentToRoom<ObjectAddMessageComposer>()
            .Select(x => ((LegacyStuffSnapshot)x.FloorItem.StuffData).Data)
            .Should()
            .Equal("2", "14");
        StatesShown(HEAD).Should().BeEmpty("the room hears of it once, as it is");
    }

    // Legs above a head are not what it stands on.
    [Fact]
    public async Task Only_legs_under_a_head_colour_it()
    {
        AddLegs(state: 2, z: 200);
        AddHead(state: 1, z: 100);

        await UseAsync(OWNER_AVATAR, LEGS);

        StatesShown(HEAD).Should().BeEmpty();
    }

    [Fact]
    public async Task Wired_toggles_the_head_through_its_animals_too()
    {
        AddLegs(state: 1);
        AddHead(state: 4);
        var toggle = _room.AddBox<WiredActionToggleItemState>(BOX, 0, 0, "wf_act_toggle_state");
        (
            await _room.SaveAsync<UpdateActionMessage>(
                BOX,
                intParams: [0],
                stuffIds: [HEAD],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        await toggle.ExecuteAsync(
            new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct },
            Ct
        );

        _room.FloorItem(HEAD).Logic.GetState().Should().Be(8);
    }

    [Theory]
    [InlineData(TOTEM, 2, 5, 2, 23)]
    [InlineData(TOTEM, 7, 10, 0, 24)]
    [InlineData(TOTEM, 9, 12, 1, 25)]
    [InlineData(TOTEM, 10, 9, 2, 26)]
    [InlineData(null, 10, 9, 2, 26)]
    [InlineData(JUNGLE_TOTEM, 1, 4, 0, 244)]
    [InlineData(JUNGLE_TOTEM, 6, 9, 1, 243)]
    [InlineData(JUNGLE_TOTEM, 11, 14, 2, 242)]
    [InlineData(JUNGLE_TOTEM, 10, 9, 2, 245)]
    public async Task Its_owner_gets_and_wears_the_effect_of_a_combination_and_the_planet_stays(
        string? combinations,
        int legs,
        int head,
        int planet,
        int effect
    )
    {
        AddTotem(legs, head, planet, combinations);

        await UseAsync(OWNER_AVATAR, PLANET);

        var given = _room.Harness.Fakes.Log.Of(nameof(IPlayerEffectGrain.GiveEffectAsync)).Single();
        Convert.ToInt32(given.Key).Should().Be(OWNER);
        given.Args[..4].Should().Equal(effect, AvatarEffectSubTypes.EFFECT, 1, false);
        Worn(nameof(IPlayerEffectGrain.ActivateEffectAsync)).Should().Equal(effect);
        StatesShown(PLANET).Should().BeEmpty();
    }

    // Every head in a combination is one that stands on its legs: in their colour.
    [Theory]
    [InlineData(2, 0, 5)]
    [InlineData(7, 1, 10)]
    [InlineData(9, 2, 12)]
    [InlineData(10, 1, 9)]
    [InlineData(1, 0, 4)]
    [InlineData(6, 1, 9)]
    [InlineData(11, 2, 14)]
    public async Task The_heads_of_the_combinations_are_ones_it_can_be_turned_to(
        int legs,
        int animal,
        int head
    )
    {
        AddLegs(legs);
        AddHead((animal + 2) % 3);

        await UseAsync(OWNER_AVATAR, HEAD);

        _room.FloorItem(HEAD).Logic.GetState().Should().Be(head);
    }

    [Theory]
    [InlineData(2, 5, 1)]
    [InlineData(3, 6, 2)]
    [InlineData(2, 9, 2)]
    public async Task In_any_other_combination_the_planet_steps_on(int legs, int head, int planet)
    {
        AddTotem(legs, head, planet);

        await UseAsync(OWNER_AVATAR, PLANET);

        StatesShown(PLANET).Should().Equal(((planet + 1) % 3).ToString());
        Given().Should().BeEmpty();
    }

    // The Totem Planet's own list stands in for itself alone.
    [Fact]
    public async Task Another_totem_without_a_list_gives_nothing()
    {
        AddLegs(2);
        AddHead(5);
        AddPlanet(2, combinations: null, className: "lt_r26_totem3");

        await UseAsync(OWNER_AVATAR, PLANET);

        StatesShown(PLANET).Should().Equal("0");
        Given().Should().BeEmpty();
    }

    [Fact]
    public async Task The_pieces_have_to_stand_in_order_on_one_tile()
    {
        AddLegs(state: 2, z: 100);
        AddHead(state: 5, z: 0);
        AddPlanet(state: 2, TOTEM, z: 200);

        await UseAsync(OWNER_AVATAR, PLANET);

        StatesShown(PLANET).Should().Equal("0");
        Given().Should().BeEmpty();
    }

    [Fact]
    public async Task Anyone_else_steps_the_planet_on_and_gets_nothing()
    {
        AddTotem(2, 5, 2);

        await UseAsync(GUEST_AVATAR, PLANET);

        StatesShown(PLANET).Should().Equal("0");
        Given().Should().BeEmpty();
    }

    // Borrowed and temporary furni carry a player's id without being theirs to keep.
    [Theory]
    [InlineData(FurniIdBands.TemporaryMin)]
    [InlineData(FurniIdBands.BuildersClubMin)]
    public async Task A_borrowed_or_temporary_planet_gives_nothing(int planetId)
    {
        AddLegs(2);
        AddHead(5);
        AddPlanet(2, TOTEM, id: planetId);

        await UseAsync(OWNER_AVATAR, planetId);

        StatesShown(planetId).Should().Equal("0");
        Given().Should().BeEmpty();
    }

    [Theory]
    [InlineData(600, false)]
    [InlineData(-1, true)]
    public async Task An_effect_they_have_running_is_put_on_again_and_not_given_twice(
        int secondsLeft,
        bool isPermanent
    )
    {
        Owns(Effect(23, inactive: 0, secondsLeft, isPermanent));
        AddTotem(2, 5, 2);

        await UseAsync(OWNER_AVATAR, PLANET);

        Given().Should().BeEmpty();
        Worn(nameof(IPlayerEffectGrain.SelectEffectAsync)).Should().Equal(23);
    }

    // The copy it gives is the one it uses: those they have waiting stay theirs.
    [Fact]
    public async Task A_copy_they_have_waiting_does_not_stand_in_for_the_totems()
    {
        Owns(Effect(23, inactive: 2, secondsLeft: -1, isPermanent: false));
        AddTotem(2, 5, 2);

        await UseAsync(OWNER_AVATAR, PLANET);

        Given().Should().Equal(23);
        Worn(nameof(IPlayerEffectGrain.ActivateEffectAsync)).Should().Equal(23);
    }

    [Fact]
    public async Task An_effect_the_hotel_would_not_give_is_not_worn()
    {
        _room.Harness.Fakes.Handlers[nameof(IPlayerEffectGrain.GiveEffectAsync)] = _ =>
            Task.FromResult(EffectGrantResult.Invalid);
        AddTotem(2, 5, 2);

        await UseAsync(OWNER_AVATAR, PLANET);

        Worn(nameof(IPlayerEffectGrain.ActivateEffectAsync)).Should().BeEmpty();
    }

    private void AddTotem(int legs, int head, int planet, string? combinations = TOTEM)
    {
        AddLegs(legs);
        AddHead(head);
        AddPlanet(planet, combinations);
    }

    private void AddLegs(int state, int z = 0) =>
        Add(LEGS, 3, z, state, 12, null, "totem_leg", (s, c) => new FurnitureTotemLegLogic(s, c));

    private void AddHead(int state, int x = 3, int z = 100) =>
        Add(HEAD, x, z, state, 15, null, "totem_head", (s, c) => new FurnitureTotemHeadLogic(s, c));

    private void AddPlanet(
        int state,
        string? combinations,
        int id = PLANET,
        int z = 200,
        string className = "totem_planet"
    ) =>
        Add(id, 3, z, state, 3, combinations, className, (s, c) =>
            new FurnitureTotemPlanetLogic(s, c)
        );

    private void Add(
        int id,
        int x,
        int z,
        int state,
        int totalStates,
        string? customParams,
        string className,
        Func<IStuffDataFactory, IRoomFloorItemContext, FurnitureTotemPieceLogic> logic
    ) =>
        _room
            .AddFloorItem(
                id,
                x,
                3,
                customParams: customParams,
                totalStates: totalStates,
                className: className,
                extraData: $$$"""{"stuff":{"Data":"{{{state}}}"}}""",
                createLogic: logic
            )
            .SetPositionZ(Altitude.FromInt(z));

    private Task MoveAsync(int id, int x, int y, int z) =>
        _room
            .Harness.Module<RoomFurniModule>()
            .MoveFloorItemAsync(
                _room.ContextFor(OWNER_AVATAR),
                _room.FloorItem(id),
                _room.Map.ToIdx(x, y),
                Altitude.FromInt(z),
                null,
                announce: true,
                Ct
            );

    private async Task UseAsync(int avatar, int item) =>
        await _room.Harness.Room.UseItemByIdAsync(_room.ContextFor(avatar), item, 0, Ct);

    private void Owns(params ImmutableArray<AvatarEffectSnapshot> effects) =>
        _room.Harness.Fakes.Handlers[nameof(IPlayerEffectGrain.GetEffectsAsync)] = _ =>
            Task.FromResult(effects);

    private static AvatarEffectSnapshot Effect(
        int id,
        int inactive,
        int secondsLeft,
        bool isPermanent
    ) =>
        new()
        {
            Type = id,
            SubType = AvatarEffectSubTypes.EFFECT,
            Duration = 3600,
            InactiveEffectsInInventory = inactive,
            SecondsLeftIfActive = secondsLeft,
            IsPermanent = isPermanent,
        };

    private IEnumerable<int> Given() => Worn(nameof(IPlayerEffectGrain.GiveEffectAsync));

    private IEnumerable<int> Worn(string call) =>
        _room.Harness.Fakes.Log.Of(call).Select(x => (int)x.Args[0]!);

    private IEnumerable<string> StatesShown(int item) =>
        _room
            .Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>()
            .Where(x => x.ObjectId == item)
            .Select(x => ((LegacyStuffSnapshot)x.StuffData).Data);
}
