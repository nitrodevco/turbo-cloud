using FluentAssertions;
using Microsoft.Extensions.Options;
using Turbo.Primitives.Action;
using Turbo.Primitives.Inventory.Grains;
using Turbo.Primitives.Pets;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots.Avatars;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Pets;
using Turbo.Rooms.Providers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// What a free pet does on its own around furni, from official client captures: pets walk onto
/// sofas and sit there at 0.45 (2026-10-18, 10 of 10 seat visits, types 12/17/37; players on the
/// same sofas sit at 1.0), and horses go to a rubber ball, kick it with a smile while the ball
/// shows state "1" for 3.5 s (2026-10-17, room "saddle club", 6 of 6 plays). Ours kept every pet
/// off seats and never went to a toy unasked.
/// </summary>
public sealed class PetFreeRoamTests
{
    private const int OWNER = 1;
    private const int PET = 40;
    private const int SEAT = 41;
    private const int TOY = 42;
    private const int DRINK = 43;
    private const int FOOD = 44;
    private const int DISABLER = 45;

    private readonly WiredRoom _room = new(10, 10);
    private readonly RoomPlayerAvatar _owner = new() { ObjectId = 5, PlayerId = OWNER };
    private PetSnapshot _pet = Horse();
    private long _now;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PetFreeRoamTests()
    {
        var harness = _room.Harness;

        _owner.SetPosition(1, 1);
        _room.Harness.State.AvatarsByObjectId[5] = _owner;
        _room.Harness.State.AvatarsByPlayerId[OWNER] = 5;
        _room.Map.AddAvatar(_owner, false);
        _room.Harness.State.RoomSnapshot = _room.Harness.State.RoomSnapshot with
        {
            AllowPets = true,
        };
        harness.Room.UseEventSystem(new TestEventBus().System);
        harness.Room.UseAvatarProvider(new RoomAvatarProvider(Options.Create(new BotConfig())));

        harness.Fakes.Handlers[nameof(IInventoryGrain.TryCheckOutPetAsync)] = _ =>
            Task.FromResult<PetSnapshot?>(_pet);
        harness.Fakes.Handlers["ApplyPetNutritionOperationAsync"] = call =>
        {
            var (current, requested, max) = (
                (int)call.Args[4]!,
                (int)call.Args[5]!,
                (int)call.Args[6]!
            );
            var nutrition = Math.Min(max, current + requested);

            return Task.FromResult(
                new PetNutritionOperationResult
                {
                    Nutrition = nutrition,
                    ActualGain = nutrition - current,
                }
            );
        };
    }

    [Fact]
    public async Task A_free_pet_wanders_onto_a_free_seat_and_sits_there_at_the_pets_seat_height()
    {
        NoDrinkWanted(toyEither: true);
        _room.AddFloorItem(SEAT, 5, 5, canWalk: false, canSit: true);
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));
        await WalkAsync();

        var pet = Pet();
        (pet.X, pet.Y).Should().Be((5, 5), "official free pets walk onto sofas");
        Status().Should().Contain("/sit 0.45", "a pet sits at 0.45 where a player sits at 1.0");
        pet.Z.Should().Be(Altitude.Zero, "the pet stays at the seat's own height");
    }

    [Fact]
    public async Task A_seated_pet_keeps_its_seat_through_its_idle_postures()
    {
        NoDrinkWanted(toyEither: true);
        _room.AddFloorItem(SEAT, 5, 5, canWalk: false, canSit: true);
        await PlaceFreeAsync();
        await DecideAsync(new ScriptedRandom(step: 1));
        await WalkAsync();

        // Weight 111 is past "std" (0-87), within "eyb" (88-138): the horse blinks.
        await DecideAsync(new ScriptedRandom(step: 111, chance: 99));

        Status().Should().Contain("/sit 0.45").And.Contain("/eyb");
    }

    [Fact]
    public async Task A_pet_on_a_seat_keeps_facing_the_seats_way_while_it_looks_round()
    {
        await SitCatOnSeatAsync();

        // Dice that have an idle pet look round, to the south-west.
        await DecideAsync(new ScriptedRandom(step: 5, chance: 99));

        Pet()
            .Rotation.Should()
            .Be(Rotation.North, "a seat holds a pet facing its way, as it holds a player");
        Status().Should().Contain("/sit 0.45 0/");
    }

    [Fact]
    public async Task A_pet_on_a_seat_turns_with_the_seat()
    {
        await SitCatOnSeatAsync();

        (
            await _room
                .Harness.Module<RoomFurniModule>()
                .MoveFloorItemByIdAsync(
                    ActionContext.CreateForSystem(1),
                    SEAT,
                    5,
                    5,
                    null,
                    Rotation.East,
                    Ct
                )
        )
            .Should()
            .BeTrue();
        await WalkAsync();

        Pet().Rotation.Should().Be(Rotation.East, "a player sitting there turns with the seat");
        Status().Should().Contain("/sit 0.45 0/");
    }

    [Theory]
    [InlineData("sit", "/sit 0.45 0/")]
    [InlineData("lay", "/lay 0.45/")]
    public async Task A_pet_told_to_rest_on_a_seat_faces_the_seats_way_at_its_seat_height(
        string word,
        string status
    )
    {
        await SitCatOnSeatAsync();
        await SayAsync("Rex stand");
        // Standing on the seat it is held by nothing, and turns as feeding it from a hand turns it.
        Pet().SetRotation(Rotation.East);

        await SayAsync($"Rex {word}");

        Pet().Rotation.Should().Be(Rotation.North, "it rests on the seat as a player sits there");
        Status().Should().Contain(status);
    }

    [Fact]
    public async Task A_saddled_horse_keeps_off_seats()
    {
        _pet = _pet with { HasSaddle = true };
        _room.AddFloorItem(SEAT, 5, 5, canWalk: false, canSit: true);
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));
        await WalkAsync();

        Status().Should().NotContain("/sit");
        (Pet().X, Pet().Y).Should().NotBe((5, 5));
    }

    [Fact]
    public async Task A_free_horse_goes_to_a_toy_on_its_own_and_kicks_it_while_the_toy_shows_it()
    {
        NoDrinkWanted();
        var toy = _room.AddFloorItem(TOY, 5, 5, "pet_toy", createLogic: (factory, ctx) =>
            new FurniturePetToyLogic(factory, ctx)
        );
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));
        await SetOffAsync();
        await WalkAsync();
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));

        Status().Should().Contain("/kck").And.Contain("/gst sml");
        toy.Logic.StuffData.GetLegacyString().Should().Be("1");

        // The room's timers run on the room clock: run every one due by then.
        await _room.Harness.Room.TimerSystem.ProcessTimersAsync(long.MaxValue, Ct);

        toy.Logic.StuffData.GetLegacyString()
            .Should()
            .NotBe("1", "the ball rests again after the play");
    }

    // The timer that rests the toy again goes with the room: a toy picked up mid-play, or in a
    // room that unloaded then, kept showing "played with" wherever it was put down next.
    [Fact]
    public async Task A_toy_picked_up_while_played_with_rests_again()
    {
        NoDrinkWanted();
        var toy = _room.AddFloorItem(TOY, 5, 5, "pet_toy", createLogic: (factory, ctx) =>
            new FurniturePetToyLogic(factory, ctx)
        );
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));
        await SetOffAsync();
        await WalkAsync();
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));

        toy.Logic.StuffData.GetLegacyString().Should().Be("1");

        await toy.Logic.OnPickupAsync(ActionContext.CreateForSystem(1), Ct);

        toy.Logic.StuffData.GetLegacyString().Should().NotBe("1");
        toy.ExtraData.GetJsonString().Should().NotContain("\"Data\":\"1\"");
    }

    [Fact]
    public async Task A_toy_stored_as_played_with_rests_when_its_room_loads()
    {
        var toy = _room.AddFloorItem(TOY, 5, 5, "pet_toy", createLogic: (factory, ctx) =>
            new FurniturePetToyLogic(factory, ctx)
        );
        await ((FurniturePetToyLogic)toy.Logic).SetLegacyDataAsync("1");

        toy.ExtraData.GetJsonString().Should().Contain("\"Data\":\"1\"");

        await toy.Logic.OnAttachAsync(Ct);

        toy.Logic.StuffData.GetLegacyString().Should().NotBe("1");
        toy.ExtraData.GetJsonString().Should().NotContain("\"Data\":\"1\"");
    }

    [Fact]
    public async Task A_horse_drinks_from_a_trough_it_cannot_stand_on_from_the_side_facing_it()
    {
        _pet = _pet with { Energy = 10 };
        AddDrink(5, 5, canWalk: false);
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));
        await SetOffAsync();
        await WalkAsync();
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));
        await RunTimersAsync();

        var pet = Pet();
        (Math.Abs(pet.X - 5) + Math.Abs(pet.Y - 5))
            .Should()
            .Be(1, "official horses drank at a trough from the tile beside it, never a corner");
        pet.Rotation.Should().Be(RotationExtensions.FromPoints(pet.X, pet.Y, 5, 5));
        Status().Should().Contain("/eat", "the horse drinks there");
    }

    [Fact]
    public async Task A_horse_beside_the_far_end_of_a_long_trough_faces_the_trough_not_its_anchor()
    {
        _pet = _pet with { Energy = 10 };
        // Over 4,5 and 5,5; the horse stands at 5,4, beside the far end.
        _room.AddFloorItem(
            DRINK,
            4,
            5,
            "pet_drink",
            canWalk: false,
            createLogic: (factory, ctx) => new FurniturePetDrinkLogic(factory, ctx),
            width: 2
        );
        await PlaceFreeAsync(5, 4);

        await DecideAsync(new ScriptedRandom(step: 1));
        await SetOffAsync();
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));

        Pet()
            .Rotation.Should()
            .Be(Rotation.South, "the trough is straight ahead of it; its anchor is on a diagonal");
        Status().Should().Contain("/gst sml", "it is served there");
    }

    [Fact]
    public async Task A_cat_faces_the_ball_it_plays_with_until_the_play_is_done()
    {
        // A cat played beside a ball facing away from it: its next decision fell due mid-play
        // and it looked round.
        _pet = Cat();
        NoDrinkWanted();
        _room.AddFloorItem(TOY, 5, 5, "pet_toy", canWalk: false, createLogic: (factory, ctx) =>
            new FurniturePetToyLogic(factory, ctx)
        );
        await PlaceFreeAsync();

        var decidedAt = await GoAndArriveAsync();

        Status().Should().Contain("/pla");

        await DecideMidActionAsync(decidedAt);

        var pet = Pet();
        pet.Rotation.Should().Be(RotationExtensions.FromPoints(pet.X, pet.Y, 5, 5));
        Status().Should().Contain("/pla", "it plays on");
    }

    [Fact]
    public async Task A_hungry_cat_faces_the_bowl_it_eats_from_until_it_has_eaten()
    {
        // Hungry under 30; one serving of 20 feeds it, so nothing sends it back to the bowl.
        _pet = Cat() with { Nutrition = 25 };
        NoDrinkWanted(toyEither: true);
        _room.AddFloorItem(
            FOOD,
            5,
            5,
            "pet_food",
            canWalk: false,
            createLogic: (factory, ctx) => new FurniturePetFoodLogic(factory, ctx),
            totalStates: 6
        );
        await PlaceFreeAsync();

        var decidedAt = await GoAndArriveAsync();

        Status().Should().Contain("/eat");

        await DecideMidActionAsync(decidedAt);

        var pet = Pet();
        pet.Rotation.Should().Be(RotationExtensions.FromPoints(pet.X, pet.Y, 5, 5));
        Status().Should().Contain("/eat", "it eats on");
    }

    [Fact]
    public async Task A_cat_on_a_walkable_ball_plays_facing_the_balls_way()
    {
        // It walked onto the ball from 4,4, heading south-east, and played looking that way.
        _pet = Cat();
        NoDrinkWanted();
        var toy = _room.AddFloorItem(TOY, 5, 5, "pet_toy", createLogic: (factory, ctx) =>
            new FurniturePetToyLogic(factory, ctx)
        );
        toy.SetRotation(Rotation.East);
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));
        await SetOffAsync();
        await WalkAsync();
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));

        (Pet().X, Pet().Y).Should().Be((5, 5), "a walkable ball is played with standing on it");

        var sent = await SentPetAsync();
        sent.Status.Should().Contain("/pla");
        sent.BodyRotation.Should().Be(Rotation.East, "a pet on the furni it uses faces its way");
    }

    [Fact]
    public async Task A_cat_told_to_play_beside_a_ball_turns_to_it_and_plays_with_it()
    {
        // It played on the spot, looking the way it had looked before, with the ball beside it.
        _pet = Cat();
        NoDrinkWanted(toyEither: true);
        var toy = _room.AddFloorItem(
            TOY,
            5,
            5,
            "pet_toy",
            canWalk: false,
            createLogic: (factory, ctx) => new FurniturePetToyLogic(factory, ctx)
        );
        await PlaceFreeAsync(4, 5);
        Pet().SetRotation(Rotation.North);

        await SayAsync("Rex play");
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));

        var sent = await SentPetAsync();
        sent.Status.Should().Contain("/pla");
        sent.BodyRotation.Should().Be(Rotation.East, "the ball is on its east");
        toy.Logic.StuffData.GetLegacyString().Should().Be("1", "the ball shows it is played with");
    }

    [Fact]
    public async Task Food_is_eaten_a_level_a_meal_from_full_and_stays_in_the_room_once_finished()
    {
        // It went down from its last state at the first meal and was full again a while after it
        // was empty, so pets came back to food they had eaten up.
        _pet = Cat() with { Nutrition = 0 };
        _room.Harness.Room.UsePetConfig(
            new PetConfig
            {
                DrinkChancePercent = 0,
                ToyPlayChancePercent = 0,
                FoodNutrition = 1,
            }
        );
        var food = _room.AddFloorItem(
            FOOD,
            5,
            5,
            "pet_food",
            canWalk: false,
            createLogic: (factory, ctx) => new FurniturePetFoodLogic(factory, ctx),
            totalStates: 3
        );
        await PlaceFreeAsync();

        var shown = new List<int>();

        for (var meal = 0; meal < 2; meal++)
        {
            await EatOnceAsync();
            shown.Add(food.Logic.GetState());
        }

        shown.Should().Equal([1, 2], "state 0 is full; each meal eats a level, 2 is the last");
        Pet().Nutrition.Should().Be(2, "both meals fed it");

        // Still hungry, and long past the time a drink would be full again.
        _room.Harness.Clock.AdvanceMs(new PetConfig().SupplyRefillMs + 1);
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));

        Pet().TargetItemId.Value.Should().BeLessThanOrEqualTo(0, "the food is finished");
        food.Logic.GetState().Should().Be(2);
        _room
            .Harness.State.ItemsById.ContainsKey((RoomObjectId)FOOD)
            .Should()
            .BeTrue("finished food stays where it is");
        _room.Harness.Fakes.Log.Of("WriteUseAsync").Should().BeEmpty();
    }

    [Fact]
    public async Task A_rested_horse_still_goes_for_a_drink_now_and_then()
    {
        AddDrink(5, 5, canWalk: true);
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));
        await SetOffAsync();
        await WalkAsync();
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));
        await RunTimersAsync();

        (Pet().X, Pet().Y)
            .Should()
            .Be((5, 5), "a walkable water bowl is drunk from standing on it");
        Status()
            .Should()
            .Contain("/eat", "official horses drank 9 times in 9 minutes, never tired");
    }

    [Fact]
    public async Task A_horse_smiles_all_the_way_to_its_drink()
    {
        AddDrink(7, 7, canWalk: true);
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));
        await SetOffAsync();
        _now += 1_000;
        await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);

        // Long after any idle gesture would have ended, the pet is still on its way.
        _now += 60_000;
        await _room.Harness.Room.PetTickSystem.ProcessPetsAsync(_now, Ct);

        Pet().IsWalking.Should().BeTrue();
        Status().Should().Contain("mv ").And.Contain("/gst sml");
    }

    [Fact]
    public async Task A_horse_with_no_drink_in_the_room_shows_it_is_thirsty()
    {
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));

        Status().Should().Contain("/gst thr");
    }

    [Fact]
    public async Task A_horse_with_no_toy_in_the_room_shows_it_wants_to_play()
    {
        NoDrinkWanted();
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));

        Status().Should().Contain("/gst plf");
    }

    [Fact]
    public async Task A_tired_horse_with_nowhere_to_rest_shows_it_is_tired_instead_of_smiling()
    {
        _pet = _pet with { Energy = 10 };
        await PlaceFreeAsync();

        // Weight 150 lands on "gst sml" (139-185); no chance is taken.
        await DecideAsync(new ScriptedRandom(step: 150, chance: 99));

        Status().Should().Contain("/gst trd").And.NotContain("gst sml");
    }

    [Fact]
    public async Task A_drink_counts_down_from_full_and_stays_in_the_room_once_empty()
    {
        // Official troughs went 4, 3, 2, 1 with the drinks (the first from 4 and from 2 alike)
        // and none was removed; ours counted up and deleted the trough at its last state.
        var drink = AddDrink(5, 5, canWalk: true, totalStates: 6);
        await drink.Logic.SetStateAsync(2);
        await PlaceFreeAsync();

        var shown = new List<int>();

        for (var serving = 0; serving < 5; serving++)
        {
            await DrinkOnceAsync();
            shown.Add(drink.Logic.GetState());
        }

        shown
            .Should()
            .Equal([4, 3, 2, 1, 0], "full (5) less one at the first drink, then one less each");
        _room
            .Harness.State.ItemsById.ContainsKey((RoomObjectId)DRINK)
            .Should()
            .BeTrue("an empty drink stays where it is");
        _room.Harness.Fakes.Log.Of("EnqueueDeletedItemAsync").Should().BeEmpty();

        await DecideAsync(new ScriptedRandom(step: 1));

        Status().Should().Contain("/gst thr", "an empty drink is no drink: the horse is thirsty");
    }

    [Fact]
    public async Task A_drink_feeds_the_horse_one_nutrition_and_leaves_its_energy()
    {
        _pet = _pet with { Energy = 50, Nutrition = 0 };
        AddDrink(5, 5, canWalk: true, totalStates: 6);
        await PlaceFreeAsync();

        await DrinkOnceAsync();

        Pet().Nutrition.Should().Be(1, "official drinks raised nutrition by one each");
        Pet().Energy.Should().Be(50, "and left energy as it was");
    }

    [Fact]
    public async Task A_horse_stands_smiling_drinks_without_it_then_smiles_as_the_drink_goes_down()
    {
        var drink = AddDrink(5, 5, canWalk: true, totalStates: 6);
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));
        await SetOffAsync();
        await WalkAsync();
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));

        Status()
            .Should()
            .Contain("/gst sml")
            .And.NotContain("/eat", "it stands at the drink first");

        await RunTimersAsync();

        Status().Should().Contain("/eat").And.NotContain("/gst", "it drinks without a gesture");
        drink.Logic.GetState().Should().Be(0, "the drink goes down only when it is done");

        await RunTimersAsync();

        Status().Should().Contain("/eat").And.Contain("/gst sml");
        drink.Logic.GetState().Should().Be(4);
    }

    [Fact]
    public async Task A_horse_stays_at_its_drink_until_it_is_done()
    {
        AddDrink(5, 5, canWalk: true, totalStates: 6);
        await PlaceFreeAsync();

        // On the room's own clock, which the drink is timed on.
        _now = RoomClockMs();
        var decidedAt = _now;
        Pets.UseRandom(new ScriptedRandom(step: 1));
        await _room.Harness.Room.PetTickSystem.ProcessPetsAsync(_now, Ct);
        await SetOffAsync();
        await WalkAsync();
        await _room.Harness.Room.PetTickSystem.ProcessPetsAsync(_now, Ct);
        await RunTimersAsync();

        // Its next decision falls due mid-drink (4 s after the last); the drink is not done.
        await _room.Harness.Room.PetTickSystem.ProcessPetsAsync(decidedAt + 4_500, Ct);

        Status()
            .Should()
            .Contain("/eat", "it drinks on")
            .And.NotContain("thr", "ours turned from its own drink, busy with it, and was thirsty");
    }

    [Fact]
    public async Task A_horse_smiles_and_turns_to_its_drink_before_it_sets_off()
    {
        AddDrink(4, 8, canWalk: true);
        await PlaceFreeAsync();
        Pet().SetRotation(Rotation.East);

        await DecideAsync(new ScriptedRandom(step: 1));

        Pet().IsWalking.Should().BeFalse("official horses stood smiling for 2 s first");
        Status().Should().Contain("/gst sml");

        await RunTimersAsync();

        Pet().Rotation.Should().Be(Rotation.South, "it turns to the drink halfway through");
        Pet().IsWalking.Should().BeFalse();

        await RunTimersAsync();

        Pet().IsWalking.Should().BeTrue("then it sets off");
    }

    [Fact]
    public async Task A_hungry_horse_keeps_its_smile_as_no_official_pet_showed_hunger()
    {
        _pet = _pet with { Nutrition = 0 };
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 150, chance: 99));

        Status().Should().Contain("/gst sml");
    }

    [Fact]
    public async Task A_switched_on_pet_movement_disabler_keeps_a_free_pet_from_walking_of_its_own()
    {
        // Official client capture 2026-12-19: a free dog walked 7 times in 100 s while the
        // disabler was off and never in 45 s while it was on, sitting, lying down and gesturing
        // where it stood. Ours had no logic for it and the dog wandered on.
        AddDrink(7, 7, canWalk: true);
        var disabler = AddPetMovementDisabler();
        await PlaceFreeAsync();
        await SwitchAsync(disabler);

        await DecideAsync(new ScriptedRandom(step: 1));
        await SetOffAsync();
        await WalkAsync();

        (Pet().X, Pet().Y).Should().Be((4, 4), "it does not go for its drink");
        Status().Should().Contain("/gst thr", "it shows it wants the drink it cannot go to");

        NoDrinkWanted(toyEither: true);
        await DecideAsync(new ScriptedRandom(step: 1));
        await WalkAsync();

        (Pet().X, Pet().Y).Should().Be((4, 4), "nor does it wander");

        await SwitchAsync(disabler);
        await DecideAsync(new ScriptedRandom(step: 1));
        await WalkAsync();

        (Pet().X, Pet().Y).Should().Be((5, 5), "switched off, it wanders again");
    }

    [Fact]
    public async Task Switching_the_pet_movement_disabler_on_stops_a_wandering_pet_on_the_tile_it_is_stepping_onto()
    {
        // Official client capture 2026-12-19: switched on just after a free dog's step to 4,3 was
        // sent, the dog stood on 4,3 and walked no further.
        NoDrinkWanted(toyEither: true);
        var disabler = AddPetMovementDisabler();
        await PlaceFreeAsync();

        // A wander three tiles right and down, to 7,7; one step of it is sent.
        await DecideAsync(new ScriptedRandom(step: 3));
        var stepping = await SentPetAsync();
        stepping.Status.Should().Contain("mv 5,5", "it has set off for 7,7");

        await SwitchAsync(disabler);
        await WalkAsync();

        Pet().IsWalking.Should().BeFalse();
        (Pet().X, Pet().Y).Should().Be((5, 5), "it finishes the step it had begun, and no more");
    }

    private IRoomFloorItem AddPetMovementDisabler() =>
        _room.AddFloorItem(DISABLER, 0, 9, "pet_movement_disable", createLogic: (factory, ctx) =>
            new FurniturePetMovementDisableLogic(factory, ctx)
        );

    private Task SwitchAsync(IRoomFloorItem disabler) =>
        disabler.Logic.OnUseAsync(ActionContext.CreateForSystem(1), 0, Ct);

    /// <summary>
    /// The pet never goes for a drink (nor a toy), so never asks for one in a room without.
    /// </summary>
    private void NoDrinkWanted(bool toyEither = false) =>
        _room.Harness.Room.UsePetConfig(
            new PetConfig { DrinkChancePercent = 0, ToyPlayChancePercent = toyEither ? 0 : 5 }
        );

    private IRoomFloorItem AddDrink(int x, int y, bool canWalk, int totalStates = 2) =>
        _room.AddFloorItem(
            DRINK,
            x,
            y,
            "pet_drink",
            canWalk: canWalk,
            createLogic: (factory, ctx) => new FurniturePetDrinkLogic(factory, ctx),
            totalStates: totalStates
        );

    private RoomPetModule Pets => _room.Harness.Module<RoomPetModule>();

    private IRoomPet Pet()
    {
        Pets.TryGetPet(PET, out var pet).Should().BeTrue();

        return pet!;
    }

    private string Status() => ((RoomPetAvatarSnapshot)Pet().GetSnapshot()).Status;

    private async Task PlaceFreeAsync(int x = 4, int y = 4)
    {
        (await Pets.PlacePetAsync(ActionContext.CreateForPlayer(OWNER, 1), PET, x, y, Ct))
            .Should()
            .BeTrue();
        await SayAsync("Rex free");
    }

    /// <summary>The owner says something in the room: a pet command when it names the pet.</summary>
    private Task SayAsync(string text) =>
        _room.Harness.Room.ChatSystem.SendChatFromPlayerAsync(
            ActionContext.CreateForPlayer(OWNER, 1),
            RoomChatType.Chat,
            text,
            0,
            0,
            null,
            Ct
        );

    /// <summary>
    /// A free cat wanders from 4,4 onto a seat facing north at 5,5, walking south-east, and sits
    /// there facing the seat's way.
    /// </summary>
    private async Task SitCatOnSeatAsync()
    {
        _pet = Cat();
        NoDrinkWanted(toyEither: true);
        _room.AddFloorItem(SEAT, 5, 5, canWalk: false, canSit: true);
        await PlaceFreeAsync();

        await DecideAsync(new ScriptedRandom(step: 1));
        await WalkAsync();

        (Pet().X, Pet().Y).Should().Be((5, 5));
        Pet().Rotation.Should().Be(Rotation.North, "it sits facing the seat's way");
        Status().Should().Contain("/sit 0.45 0/");
    }

    /// <summary>One decision of the pet's, with the given dice, well after its last.</summary>
    private Task DecideAsync(Random random)
    {
        Pets.UseRandom(random);
        // Well past anything the room timed on its own clock too (a drink holds the pet till done).
        _now = Math.Max(_now, RoomClockMs()) + 1_000_000L;

        return _room.Harness.Room.PetTickSystem.ProcessPetsAsync(_now, Ct);
    }

    /// <summary>
    /// One whole drink: the pet decides, leads in, walks there (once), is served, drinks and is
    /// done.
    /// </summary>
    private async Task DrinkOnceAsync()
    {
        await DecideAsync(new ScriptedRandom(step: 1));
        await SetOffAsync();
        await WalkAsync();
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));
        await RunTimersAsync();
        await RunTimersAsync();
    }

    /// <summary>One whole meal: the hungry pet decides, walks to the food (once) and eats.</summary>
    private async Task EatOnceAsync()
    {
        await DecideAsync(new ScriptedRandom(step: 1));
        await WalkAsync();
        await DecideAsync(new ScriptedRandom(step: 1, chance: 99));
    }

    /// <summary>The room's next update, and the pet as the client is told of it there.</summary>
    private async Task<RoomAvatarSnapshot> SentPetAsync()
    {
        _now += 1_000;
        await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);

        return _room
            .Harness.Fakes.AvatarUpdates()
            .SelectMany(x => x)
            .Last(x => x.ObjectId == Pet().ObjectId);
    }

    /// <summary>
    /// The pet decides on the room's clock (its next decision then falls due 4 s on), goes for a
    /// supply and is served there 3 s after it decided; the time it decided is returned.
    /// </summary>
    private async Task<long> GoAndArriveAsync()
    {
        _now = RoomClockMs();
        var decidedAt = _now;
        Pets.UseRandom(new ScriptedRandom(step: 1));
        await _room.Harness.Room.PetTickSystem.ProcessPetsAsync(_now, Ct);
        await SetOffAsync();
        await WalkAsync();

        _room.Harness.Clock.AdvanceMs(3_000);
        await _room.Harness.Room.PetTickSystem.ProcessPetsAsync(RoomClockMs(), Ct);

        return decidedAt;
    }

    /// <summary>
    /// The pet's next decision, due 4.5 s after the last and so mid-action, with dice that have
    /// an idle pet look round (to the south-west, which no side of an item faces).
    /// </summary>
    private Task DecideMidActionAsync(long decidedAt)
    {
        Pets.UseRandom(new ScriptedRandom(step: 5, chance: 99));

        return _room.Harness.Room.PetTickSystem.ProcessPetsAsync(decidedAt + 4_500, Ct);
    }

    /// <summary>The pet's lead-in: it turns to the item, then sets off.</summary>
    private async Task SetOffAsync()
    {
        await RunTimersAsync();
        await RunTimersAsync();
    }

    /// <summary>
    /// One pass of the room's timers on the room clock: every one due by then runs, while one a
    /// callback schedules waits for the next pass.
    /// </summary>
    private Task RunTimersAsync() =>
        _room.Harness.Room.TimerSystem.ProcessTimersAsync(long.MaxValue, Ct);

    /// <summary>The room clock (RoomGrain.NowMs) that timed actions are set on.</summary>
    private long RoomClockMs() => _room.Harness.NowMs();

    private async Task WalkAsync()
    {
        for (var step = 0; step < 10 && Pet().IsWalking; step++)
        {
            _now += 1_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
        }

        _now += 1_000;
        await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
    }

    /// <summary>
    /// Every range roll lands <paramref name="step"/> above its minimum (a wander goes one tile
    /// right and down); a percent roll comes up <paramref name="chance"/> (0: every chance taken).
    /// </summary>
    private sealed class ScriptedRandom(int step, int chance = 0) : Random
    {
        public override int Next(int maxValue) =>
            maxValue == 100 ? chance : Math.Min(0, maxValue - 1);

        public override int Next(int minValue, int maxValue) =>
            minValue < 0
                ? Math.Clamp(step, minValue, maxValue - 1)
                : Math.Clamp(minValue + step, minValue, Math.Max(minValue, maxValue - 1));
    }

    /// <summary>A cat: no idle actions of its own type, so an idle one looks round.</summary>
    private static PetSnapshot Cat() =>
        Horse() with
        {
            Figure = Horse().Figure with { TypeId = PetTypes.CAT, CustomParts = [] },
        };

    private static PetSnapshot Horse() =>
        new()
        {
            Id = PET,
            OwnerId = OWNER,
            OwnerName = "owner",
            RoomId = null,
            Name = "Rex",
            Figure = new PetFigureSnapshot
            {
                TypeId = PetTypes.HORSE,
                PaletteId = 3,
                Color = "FFFFFF",
                BreedId = 0,
                CustomParts = [2, -1, 1, 3, -1, 1],
            },
            Level = 10,
            Experience = 0,
            Energy = 100,
            Nutrition = 100,
            Respect = 0,
            RarityLevel = 0,
            HasSaddle = false,
            AnyoneCanRide = false,
            HasBreedingPermission = false,
            X = 0,
            Y = 0,
            Z = Altitude.Zero,
            Rotation = Rotation.South,
            CreatedAtUtc = DateTime.UtcNow,
            WateredAtUtc = DateTime.UtcNow,
            HarvestedAtUtc = null,
        };
}
