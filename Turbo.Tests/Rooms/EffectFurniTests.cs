using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Players;
using Turbo.Primitives.Quests;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Furni that put avatar effects on, through the room's use and walk paths as the client reaches
/// them; the effect is each definition's <c>customparams</c>, as Habbo's furni data gives it.
/// An effect box (<c>fxbox_fx116</c>, 116) is opened once by its owner and the effect is theirs
/// for good; the Habbo Gun Vender (182) serves whoever uses it; the Builders Club water block
/// (30) puts its effect on whoever stands on it, and so does each water furni (Wade, Splash...);
/// an advert tile (157) lights up while stood on and gives its effect to keep. A trap holds who
/// steps onto it while armed.
/// </summary>
public sealed class EffectFurniTests
{
    private const int FURNI = 70;
    private const int OWNER_AVATAR = 1;
    private const int GUEST_AVATAR = 2;
    private const int OWNER = 100 + OWNER_AVATAR;
    private const int GUEST = 100 + GUEST_AVATAR;

    /// <summary>One avatar cycle, the time a step takes.</summary>
    private const int TICK_MS = 500;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10);

    public EffectFurniTests()
    {
        _room.Harness.Room.UseRoomConfig(new RoomConfig { VendingDispenseMs = 0 });
        _room.Harness.State.RoomSnapshot = _room.Harness.State.RoomSnapshot with
        {
            OwnerId = (PlayerId)OWNER,
        };
        _room.Harness.State.NextAvatarBoundaryMs = _room.Harness.NowMs() + TICK_MS;
    }

    [Fact]
    public async Task An_effect_box_opened_by_its_owner_is_gone_and_its_effect_is_theirs_for_good_and_worn()
    {
        _room.Enter(OWNER_AVATAR, 5, 5);
        AddFurni(FURNI, 3, 3, "effect_box", "116", (s, c) => new FurnitureEffectBoxLogic(s, c));

        await UseAsync(OWNER, FURNI);

        Grants().Should().Equal((OWNER, 116, true));
        ItemExists(FURNI).Should().BeFalse();
        _room.Harness.Fakes.Log.Of("SelectEffectAsync").Select(x => x.Args[0]).Should().Equal(116);
    }

    [Fact]
    public async Task Nobody_but_its_owner_can_open_an_effect_box()
    {
        _room.Enter(GUEST_AVATAR, 5, 5);
        AddFurni(FURNI, 3, 3, "effect_box", "116", (s, c) => new FurnitureEffectBoxLogic(s, c));

        await UseAsync(GUEST, FURNI);

        Grants().Should().BeEmpty();
        ItemExists(FURNI).Should().BeTrue();
    }

    // A borrowed box carries the borrower's id, a copy placed by Place Temporary Furni the wired
    // box owner's; neither is theirs to keep, so neither opens into an effect that is.
    [Theory]
    [InlineData(FurniIdBands.TemporaryMin)]
    [InlineData(FurniIdBands.BuildersClubMin)]
    public async Task A_borrowed_or_temporary_effect_box_does_not_open_for_its_owner(int id)
    {
        _room.Enter(OWNER_AVATAR, 5, 5);
        AddFurni(id, 3, 3, "effect_box", "116", (s, c) => new FurnitureEffectBoxLogic(s, c));

        await UseAsync(OWNER, id);

        Grants().Should().BeEmpty();
        ItemExists(id).Should().BeTrue();
    }

    [Fact]
    public async Task An_effect_box_whose_effect_the_owner_has_for_good_stays_shut()
    {
        _room.Harness.Fakes.Handlers["GiveEffectAsync"] = _ =>
            Task.FromResult(EffectGrantResult.AlreadyPermanent);
        _room.Enter(OWNER_AVATAR, 5, 5);
        AddFurni(FURNI, 3, 3, "effect_box", "116", (s, c) => new FurnitureEffectBoxLogic(s, c));

        await UseAsync(OWNER, FURNI);

        ItemExists(FURNI).Should().BeTrue();
        _room.Harness.Fakes.Log.Of("SelectEffectAsync").Should().BeEmpty();
    }

    [Fact]
    public async Task The_gun_vender_puts_its_effect_on_whoever_uses_it_from_beside_it()
    {
        var guest = _room.Enter(GUEST_AVATAR, 3, 4);
        AddFurni(
            FURNI,
            3,
            3,
            "effect_provider",
            "182",
            (s, c) => new FurnitureEffectProviderLogic(s, c),
            totalStates: 2,
            usage: FurnitureUsageType.Everybody
        );

        await UseAsync(GUEST, FURNI);
        await WalkUntilStoppedAsync(guest);

        guest.EffectId.Should().Be(182);
        Grants().Should().BeEmpty("the hotel's effect is not added to the player's own");
    }

    [Fact]
    public async Task Crossing_a_water_area_wears_its_effect_all_the_way_and_takes_it_off_after()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddArea(FURNI, 2, 3);
        AddArea(FURNI + 1, 3, 3);

        await WalkToAsync(avatar, 4, 3, onEachStep: () =>
        {
            var x = avatar.NextTileId >= 0 ? _room.Map.GetTileXY(avatar.NextTileId).x : avatar.X;

            if (x is 2 or 3)
                avatar.EffectId.Should().Be(30, $"standing on the water at x {x}");
        });

        (avatar.X, avatar.Y).Should().Be((4, 3));
        avatar.EffectId.Should().Be(0);
        EffectMessages(avatar).Should().Equal([30, 0], "it is put on once and taken off once");
        // Swimming (AvatarInfoWidget.isSwimming: 29, 30, 185) counts once for a swim task.
        _room
            .Harness.Fakes.Log.Of("RecordActionAsync")
            .Select(x => (Convert.ToInt32(x.Key), x.Args[0]))
            .Should()
            .Equal((OWNER, RewardTrackActionTypes.SWIM));
    }

    // Official client capture 2026-12-23: a pool's and a shallow's effect were shown over a wired
    // one, which was back when the user left; a trampoline's went on and off with nothing sent.
    [Theory]
    [InlineData("29", 5, 29, 5)]
    [InlineData("30", 5, 30, 5)]
    [InlineData("193", 5)]
    public async Task Swimming_is_shown_over_a_wired_effect_and_nothing_else_is(
        string customParams,
        params int[] shown
    )
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddArea(FURNI, 2, 3, customParams);
        await _room
            .Harness.Module<RoomAvatarModule>()
            .SetAvatarWiredEffectAsync(avatar.ObjectId, 5, Ct);

        await WalkToAsync(avatar, 2, 3);
        avatar.EffectId.Should().Be(int.Parse(customParams));
        await WalkToAsync(avatar, 4, 3);

        EffectMessages(avatar).Should().Equal(shown);
    }

    // The water furni, with the custom params Habbo's furni data gives them: the first is the
    // effect (Wade, Splash, Wade in Swamp, Splash Evil, Swimming). They put on none.
    [Theory]
    [InlineData("bw_water_1", "30,0.5", 30)]
    [InlineData("sunsetcafe_c20_shallow", "30,0", 30)]
    [InlineData("bw_water_2", "28,1.5", 28)]
    [InlineData("hween10_pond", "37,0.5,1", 37)]
    [InlineData("hween_c15_sdwater", "184,1.5", 184)]
    [InlineData("stellar_c23_galaxywater", "29,0.5", 29)]
    public async Task Crossing_water_wears_its_effect_all_the_way_and_takes_it_off_after(
        string name,
        string customParams,
        int effectId
    )
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddWater(FURNI, 2, 3, customParams);
        AddWater(FURNI + 1, 3, 3, customParams);

        await WalkToAsync(avatar, 4, 3, onEachStep: () =>
        {
            var x = avatar.NextTileId >= 0 ? _room.Map.GetTileXY(avatar.NextTileId).x : avatar.X;

            if (x is 2 or 3)
                avatar.EffectId.Should().Be(effectId, $"standing in {name} at x {x}");
        });

        (avatar.X, avatar.Y).Should().Be((4, 3));
        avatar.EffectId.Should().Be(0);
        EffectMessages(avatar)
            .Should()
            .Equal([effectId, 0], "it is put on once and taken off once");
    }

    [Fact]
    public async Task An_avatar_that_put_on_another_effect_on_the_water_keeps_it_stepping_off()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddArea(FURNI, 2, 3);

        await WalkToAsync(avatar, 2, 3);
        avatar.SetEffect(7);
        await WalkToAsync(avatar, 3, 3);

        avatar.EffectId.Should().Be(7);
    }

    // Official client capture 2026-12-24 (present trap, star shower): state 1 as the step onto it
    // begins, the effect 0.5 s after it lands, state 0 at the step off.
    [Fact]
    public async Task An_effect_tile_gives_its_effect_to_keep_and_lights_up_while_it_is_stood_on()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        var tile = AddTile(FURNI, 2, 3, "157");

        await WalkToAsync(avatar, 2, 3);

        tile.Logic.GetState().Should().Be(1);
        avatar.EffectId.Should().Be(0, "they have only just landed on it");

        await PassTimeAsync(TICK_MS);

        avatar.EffectId.Should().Be(157);

        await WalkToAsync(avatar, 3, 3);

        tile.Logic.GetState().Should().Be(0);
        avatar.EffectId.Should().Be(157, "the new-user room's tiles hand out effects to keep");
    }

    // Official client capture 2026-12-24 (present trap, star shower, bauble trap): the state went
    // to 1 and back, and no effect was sent.
    [Fact]
    public async Task Walking_across_an_effect_tile_lights_it_up_and_gives_no_effect()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        var tile = AddTile(FURNI, 2, 3, "157");
        var states = new List<int>();

        await WalkToAsync(avatar, 4, 3, () => states.Add(tile.Logic.GetState()));
        await PassTimeAsync(TICK_MS);

        states.Should().Contain(1).And.EndWith(0);
        EffectMessages(avatar).Should().BeEmpty();
    }

    // Official client capture 2026-12-24 (bauble trap): clicked away 15 ms after landing, the user
    // set out 0.5 s after it and was sent the effect in the same cycle.
    [Fact]
    public async Task Who_steps_off_an_effect_tile_at_the_next_cycle_still_gets_its_effect()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddTile(FURNI, 2, 3, "53");

        await WalkToAsync(avatar, 2, 3);
        await WalkToAsync(avatar, 3, 3);

        avatar.EffectId.Should().Be(53);
    }

    [Fact]
    public async Task The_new_user_rooms_remove_tile_takes_the_effect_off()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddTile(FURNI, 2, 3, "2,0");
        AddTile(FURNI + 1, 4, 3, "0,0");

        await WalkToAsync(avatar, 2, 3);
        await PassTimeAsync(TICK_MS);

        avatar.EffectId.Should().Be(2);

        await WalkToAsync(avatar, 4, 3);
        await PassTimeAsync(TICK_MS);

        avatar.EffectId.Should().Be(0);
    }

    // Official client capture 2026-12-24: a bot got a star shower's 4 and a trampoline's 193; a pet
    // set off the star shower's state but neither its effect nor the trampoline, and an armed snow
    // trap caught neither.
    [Theory]
    [InlineData(false, "effect_tile", 1, 157)]
    [InlineData(true, "effect_tile", 1, 0)]
    [InlineData(false, "effect_area", 1, 193)]
    [InlineData(true, "effect_area", 0, 0)]
    [InlineData(false, "effect_trap", 1, 0)]
    [InlineData(true, "effect_trap", 1, 0)]
    public async Task Bots_count_on_tiles_and_areas_pets_only_press_a_tile_and_a_trap_catches_neither(
        bool isPet,
        string logicName,
        int state,
        int effectId
    )
    {
        var walks = new RoomWalks(_room);
        IRoomAvatar avatar = isPet ? walks.AddPet(1, 3) : walks.AddBot(1, 3);
        var furni = logicName switch
        {
            "effect_tile" => AddTile(FURNI, 2, 3, "157"),
            "effect_area" => AddTrampoline(FURNI, 2, 3),
            _ => AddTrap(FURNI, 2, 3, "163,3000"),
        };

        await WalkNpcToAsync(avatar, 2, 3);
        await PassTimeAsync(TICK_MS);

        (furni.Logic.GetState(), avatar.EffectId).Should().Be((state, effectId));

        await WalkNpcToAsync(avatar, 4, 3);

        (avatar.X, avatar.Y).Should().Be((4, 3));
    }

    // Official client capture 2026-12-24: a star shower, a treadmill, a trampoline and a pool all
    // came with usage 0, and using one did nothing.
    [Theory]
    [InlineData("effect_tile")]
    [InlineData("effect_area")]
    public async Task Nobody_can_use_an_effect_tile_or_area(string logicName)
    {
        _room.Enter(OWNER_AVATAR, 5, 5);
        var furni =
            logicName == "effect_tile" ? AddTile(FURNI, 2, 3, "157") : AddTrampoline(FURNI, 2, 3);

        await UseAsync(OWNER, FURNI);

        furni.Logic.GetUsagePolicy().Should().Be(FurnitureUsageType.Nobody);
        furni.Logic.GetState().Should().Be(0);
    }

    // Official client capture 2026-12-23: a trampoline, a treadmill and a cross trainer go to
    // state 1 at the step on and back to 0 at the step off.
    [Fact]
    public async Task A_trampoline_moves_while_somebody_is_on_it()
    {
        var first = _room.Enter(OWNER_AVATAR, 1, 3);
        var second = _room.Enter(GUEST_AVATAR, 1, 5);
        var castle = AddTrampoline(FURNI, 2, 3, width: 2, length: 2);

        await WalkToAsync(first, 2, 3);
        castle.Logic.GetState().Should().Be(1);

        await WalkToAsync(second, 2, 4);
        await WalkToAsync(first, 1, 3);
        castle.Logic.GetState().Should().Be(1, "the other one is still on it");

        await WalkToAsync(second, 1, 5);
        castle.Logic.GetState().Should().Be(0);
        (first.EffectId, second.EffectId).Should().Be((0, 0));
    }

    [Fact]
    public async Task A_trampoline_stops_when_who_was_on_it_leaves_the_room()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        var trampoline = AddTrampoline(FURNI, 2, 3);

        await WalkToAsync(avatar, 2, 3);
        await _room
            .Harness.Module<RoomAvatarModule>()
            .RemoveAvatarFromPlayerAsync(ActionContext.CreateForPlayer(OWNER, 1), OWNER, Ct);
        await PassTimeAsync(TICK_MS);

        trampoline.Logic.GetState().Should().Be(0);
    }

    // Official client capture 2026-12-24: a pool (hotel_c18_pool) went to state 1 and back to 0,
    // though Habbo's furni data lists no states for it.
    [Fact]
    public async Task A_pool_shows_that_it_is_stood_in_though_its_data_lists_no_states()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        var pool = AddArea(FURNI, 2, 3, "29", totalStates: 0);

        await WalkToAsync(avatar, 2, 3);

        (avatar.EffectId, pool.Logic.GetState()).Should().Be((29, 1));

        await WalkToAsync(avatar, 3, 3);

        (avatar.EffectId, pool.Logic.GetState()).Should().Be((0, 0));
    }

    // Official client capture 2026-12-24 (cross trainer): on it with 233 kept from a tile, 195 and
    // then 0 at the step off.
    [Fact]
    public async Task What_was_kept_before_an_area_does_not_come_back_after_it()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        avatar.SetEffect(233);
        AddTrampoline(FURNI, 2, 3);

        await WalkToAsync(avatar, 4, 3);

        EffectMessages(avatar).Should().Equal(193, 0);
    }

    // Official client capture 2026-12-24: the UserUpdate of the step onto it already faces its way,
    // also for one walking on across it.
    [Theory]
    [InlineData(Rotation.North)]
    [InlineData(Rotation.South)]
    public async Task A_treadmill_turns_who_steps_onto_it_the_way_it_faces(Rotation facing)
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        var treadmill = AddTreadmill(FURNI, 2, 3, facing);
        var onIt = new List<Rotation>();

        await WalkToAsync(avatar, 4, 3, () =>
        {
            if (avatar.NextTileId == _room.Map.ToIdx(2, 3))
                onIt.Add(avatar.Rotation);
        });

        onIt.Should().Equal(facing);
        avatar.Rotation.Should().Be(Rotation.East, "it walks off facing its own way");
        (avatar.EffectId, treadmill.Logic.GetState()).Should().Be((0, 0));
    }

    [Fact]
    public async Task A_treadmill_turned_under_somebody_turns_them_too()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        var treadmill = AddTreadmill(FURNI, 2, 3, Rotation.North);

        await WalkToAsync(avatar, 2, 3);
        (avatar.Rotation, avatar.HeadRotation).Should().Be((Rotation.North, Rotation.North));

        treadmill.SetRotation(Rotation.East);
        _room.Map.ComputeTile(2, 3);
        await PassTimeAsync(TICK_MS);

        (avatar.Rotation, avatar.HeadRotation).Should().Be((Rotation.East, Rotation.East));
    }

    [Fact]
    public async Task Using_a_trap_arms_and_disarms_it_whatever_states_its_asset_draws()
    {
        _room.Enter(OWNER_AVATAR, 5, 5);
        var gutsFloor = AddTrap(FURNI, 2, 3, "163,3000", armed: false, totalStates: 1);

        await UseAsync(OWNER, FURNI);
        gutsFloor.Logic.GetState().Should().Be(1);

        await UseAsync(OWNER, FURNI);
        gutsFloor.Logic.GetState().Should().Be(0);
    }

    [Fact]
    public async Task A_disarmed_trap_does_nothing_to_who_steps_onto_it()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddTrap(FURNI, 2, 3, "163,3000", armed: false);

        await WalkToAsync(avatar, 4, 3);

        (avatar.X, avatar.Y).Should().Be((4, 3));
        EffectMessages(avatar).Should().BeEmpty();
    }

    // Official client capture 2026-12-23 and 2026-12-24 (mouse trap 4, snow trap 163, clown car
    // 163): the effect goes out with a delay of 500 as the step onto it begins, and the one kept
    // before comes back 3.5 s later. A click 2.8 s after the step began was dropped, one at 3.0 s
    // or later walked them off at the next cycle. It stays armed, and disarming it meanwhile ends
    // nothing early.
    [Theory]
    [InlineData("4,3000", 233, 4)]
    [InlineData("163,3000", 0, 163)]
    public async Task An_armed_trap_holds_who_steps_onto_it_and_gives_back_what_they_wore(
        string customParams,
        int worn,
        int effectId
    )
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        avatar.SetEffect(worn);
        var trap = AddTrap(FURNI, 2, 3, customParams);

        // Landing on it, half a second after the step began.
        await WalkToAsync(avatar, 4, 3);

        (avatar.X, avatar.Y).Should().Be((2, 3), "the walk across it ends on it");
        avatar.HasStatus(AvatarStatusType.Move).Should().BeFalse();
        trap.Logic.GetState().Should().Be(1, "it stays armed");

        await UseAsync(OWNER, FURNI);
        await PassTimeAsync(2_499);
        (await TryWalkAsync(avatar, 4, 3)).Should().BeFalse("it still holds them");

        await PassTimeAsync(1);
        (await TryWalkAsync(avatar, 4, 3)).Should().BeTrue();
        avatar.EffectId.Should().Be(effectId);

        await PassTimeAsync(TICK_MS);

        avatar.HasStatus(AvatarStatusType.Move).Should().BeTrue();
        SentEffects(avatar).Should().Equal((effectId, 500), (worn, 0));
    }

    // Official client capture 2026-12-24 (broken baubles, wearing 233): held as long, and no
    // AvatarEffect at all.
    [Fact]
    public async Task A_trap_without_an_effect_holds_and_leaves_the_worn_one_alone()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        avatar.SetEffect(233);
        AddTrap(FURNI, 2, 3, "0,3000");

        await WalkToAsync(avatar, 2, 3);
        (await TryWalkAsync(avatar, 4, 3)).Should().BeFalse();

        await PassTimeAsync(3_000);

        EffectMessages(avatar).Should().BeEmpty();
        avatar.EffectId.Should().Be(233);
        (await TryWalkAsync(avatar, 4, 3)).Should().BeTrue();
    }

    // Official client capture 2026-12-24 (water trap, 2x2): a walk from one of its tiles to another
    // sent 28 again with its delay of 500, and 0 again 3.5 s later.
    [Fact]
    public async Task A_trap_catches_again_on_a_step_from_one_of_its_tiles_to_another()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddTrap(FURNI, 2, 3, "28,3000", width: 2, length: 2);

        await WalkToAsync(avatar, 2, 3);
        await PassTimeAsync(3_000);
        await WalkToAsync(avatar, 3, 4);

        (await TryWalkAsync(avatar, 5, 5)).Should().BeFalse();
        SentEffects(avatar).Should().Equal((28, 500), (0, 0), (28, 500));
    }

    [Fact]
    public async Task A_trap_lets_everyone_it_caught_go_in_their_own_time()
    {
        var first = _room.Enter(OWNER_AVATAR, 1, 3);
        var second = _room.Enter(GUEST_AVATAR, 1, 4);
        AddTrap(FURNI, 2, 3, "163,3000", width: 2, length: 2);

        await WalkToAsync(first, 2, 3);
        await PassTimeAsync(1_500);
        await WalkToAsync(second, 2, 4);
        await PassTimeAsync(TICK_MS);

        (first.EffectId, second.EffectId).Should().Be((0, 163));
        (await TryWalkAsync(second, 5, 5)).Should().BeFalse();

        await PassTimeAsync(2_500);

        second.EffectId.Should().Be(0);
    }

    // Official client capture 2026-12-24 (water trap): picked up 1.0 s after the step onto it began,
    // a click 0.3 s later was still dropped and the effect went at 3.5 s.
    [Fact]
    public async Task Picking_a_trap_up_frees_nobody_early()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        var trap = AddTrap(FURNI, 2, 3, "163,3000");

        await WalkToAsync(avatar, 2, 3);
        await _room
            .Harness.Module<RoomObjectModule>()
            .RemoveObjectAsync(ActionContext.CreateForPlayer(OWNER, 1), trap, Ct);
        await PassTimeAsync(TICK_MS);

        (await TryWalkAsync(avatar, 4, 3)).Should().BeFalse();
        avatar.EffectId.Should().Be(163);

        await PassTimeAsync(2_500);

        avatar.EffectId.Should().Be(0);
    }

    // Official client capture 2026-12-24: 163 over a wired 5, and 5 again after it.
    [Fact]
    public async Task A_traps_effect_is_shown_over_a_wired_one()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        avatar.SetWiredEffect(5);
        AddTrap(FURNI, 2, 3, "163,3000");

        await WalkToAsync(avatar, 2, 3);
        await PassTimeAsync(3_000);

        SentEffects(avatar).Should().Equal((163, 500), (5, 0));
    }

    [Fact]
    public async Task Stepping_from_a_trampoline_into_a_trap_does_not_bring_the_trampolines_effect_back()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddTrampoline(FURNI, 2, 3);
        AddTrap(FURNI + 1, 3, 3, "163,3000");

        await WalkToAsync(avatar, 3, 3);
        await PassTimeAsync(3_000);

        EffectMessages(avatar).Should().Equal(193, 163, 0);
    }

    // Official client capture 2026-12-24: frozen by wired in a snow trap, nothing was sent as the
    // trap's time ended, and a click after it was still dropped.
    [Fact]
    public async Task What_is_put_on_in_a_trap_is_kept_and_a_freeze_outlasts_it()
    {
        var avatar = _room.Enter(OWNER_AVATAR, 1, 3);
        AddTrap(FURNI, 2, 3, "163,3000");

        await WalkToAsync(avatar, 2, 3);
        avatar.SetFrozen(true);
        avatar.SetEffect(218, AvatarEffectSource.Freeze);
        await PassTimeAsync(3_500);

        avatar.EffectId.Should().Be(218);
        avatar.KeptEffectId.Should().Be(0, "a thaw does not bring the trap's effect back");
        (await TryWalkAsync(avatar, 4, 3)).Should().BeFalse("they are still frozen");
    }

    private Task UseAsync(int playerId, int objectId) =>
        _room.Harness.Room.UseItemByIdAsync(
            ActionContext.CreateForPlayer(playerId, 1),
            objectId,
            param: -1,
            Ct
        );

    private Task<bool> TryWalkAsync(RoomPlayerAvatar avatar, int x, int y) =>
        _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(avatar), x, y, Ct);

    /// <summary>Room time passes, as the room's tick has it: avatars on their cycle, then timers.</summary>
    private async Task PassTimeAsync(int ms, Action? onEachCycle = null)
    {
        var state = _room.Harness.State;
        var end = _room.Harness.NowMs() + ms;

        while (_room.Harness.NowMs() < end)
        {
            var isCycle = state.NextAvatarBoundaryMs <= end;
            var next = isCycle ? state.NextAvatarBoundaryMs : end;

            _room.Clock.Advance(TimeSpan.FromMilliseconds(next - _room.Harness.NowMs()));
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(next, Ct);
            await _room.Harness.Module<RoomTimerSystem>().ProcessTimersAsync(next, Ct);

            if (isCycle)
                onEachCycle?.Invoke();
        }
    }

    /// <summary>Walks the avatar there; it has just landed when this is done.</summary>
    private async Task WalkToAsync(RoomPlayerAvatar avatar, int x, int y, Action? onEachStep = null)
    {
        (await TryWalkAsync(avatar, x, y)).Should().BeTrue();
        await WalkUntilStoppedAsync(avatar, onEachStep);
    }

    private async Task WalkNpcToAsync(IRoomAvatar avatar, int x, int y)
    {
        (await _room.Harness.Module<RoomAvatarModule>().WalkAvatarToAsync(avatar, x, y, Ct))
            .Should()
            .BeTrue();
        await WalkUntilStoppedAsync(avatar);
    }

    private async Task WalkUntilStoppedAsync(IRoomAvatar avatar, Action? onEachStep = null)
    {
        for (var tick = 0; tick < 30 && avatar.IsWalking; tick++)
            await PassTimeAsync(TICK_MS, onEachStep);
    }

    private List<(int Player, int EffectId, bool Permanent)> Grants() =>
        [
            .. _room
                .Harness.Fakes.Log.Of("GiveEffectAsync")
                .Select(x => (Convert.ToInt32(x.Key), (int)x.Args[0]!, (bool)x.Args[3]!)),
        ];

    private List<int> EffectMessages(RoomPlayerAvatar avatar) =>
        [.. SentEffects(avatar).Select(x => x.EffectId)];

    private List<(int EffectId, int DelayMs)> SentEffects(RoomPlayerAvatar avatar) =>
        [
            .. _room
                .Harness.Fakes.SentToRoom<AvatarEffectMessageComposer>()
                .Where(x => x.ObjectId == avatar.ObjectId)
                .Select(x => (x.EffectId, x.DelayMilliseconds)),
        ];

    private bool ItemExists(int objectId) =>
        _room.Harness.State.ItemsById.ContainsKey((RoomObjectId)objectId);

    private IRoomFloorItem AddTile(int objectId, int x, int y, string customParams) =>
        AddFurni(
            objectId,
            x,
            y,
            "effect_tile",
            customParams,
            (s, c) => new FurnitureEffectTileLogic(s, c),
            totalStates: 2,
            canWalk: true
        );

    private IRoomFloorItem AddTrampoline(
        int objectId,
        int x,
        int y,
        string customParams = "193",
        int width = 1,
        int length = 1
    ) =>
        AddFurni(
            objectId,
            x,
            y,
            "effect_area",
            customParams,
            (s, c) => new FurnitureEffectAreaLogic(s, c),
            totalStates: 2,
            canWalk: true,
            width: width,
            length: length
        );

    private IRoomFloorItem AddTrap(
        int objectId,
        int x,
        int y,
        string customParams,
        bool armed = true,
        int totalStates = 2,
        int width = 1,
        int length = 1
    )
    {
        var trap = AddFurni(
            objectId,
            x,
            y,
            "effect_trap",
            customParams,
            (s, c) => new FurnitureEffectTrapLogic(s, c),
            totalStates,
            canWalk: true,
            width: width,
            length: length
        );

        trap.Logic.StuffData.SetState(armed ? "1" : "0");

        return trap;
    }

    private IRoomFloorItem AddTreadmill(int objectId, int x, int y, Rotation facing)
    {
        var treadmill = AddFurni(
            objectId,
            x,
            y,
            "effect_area_directional",
            "194",
            (s, c) => new FurnitureDirectionalEffectAreaLogic(s, c),
            totalStates: 2,
            canWalk: true
        );

        treadmill.SetRotation(facing);

        return treadmill;
    }

    private IRoomFloorItem AddArea(
        int objectId,
        int x,
        int y,
        string customParams = "30",
        int totalStates = 1
    ) =>
        AddFurni(
            objectId,
            x,
            y,
            "effect_area",
            customParams,
            (s, c) => new FurnitureEffectAreaLogic(s, c),
            totalStates,
            canWalk: true
        );

    private IRoomFloorItem AddWater(int objectId, int x, int y, string customParams) =>
        AddFurni(
            objectId,
            x,
            y,
            "furniture_water_area",
            customParams,
            (s, c) => new FurnitureWaterAreaLogic(s, c),
            canWalk: true
        );

    private IRoomFloorItem AddFurni(
        int objectId,
        int x,
        int y,
        string logicName,
        string customParams,
        Func<IStuffDataFactory, IRoomFloorItemContext, FurnitureFloorLogic> logic,
        int totalStates = 1,
        FurnitureUsageType usage = FurnitureUsageType.Controller,
        bool canWalk = false,
        int width = 1,
        int length = 1
    )
    {
        var item = new RoomFloorItem
        {
            ObjectId = objectId,
            OwnerId = OWNER,
            OwnerName = "owner",
            Definition = new FurnitureDefinitionSnapshot
            {
                Id = 1000 + objectId,
                SpriteId = 1000 + objectId,
                Name = logicName,
                ProductType = ProductType.Floor,
                FurniCategory = FurnitureCategory.Default,
                LogicName = logicName,
                TotalStates = totalStates,
                Width = width,
                Length = length,
                StackHeight = Altitude.FromInt(canWalk ? 0 : 100),
                CanStack = canWalk,
                CanWalk = canWalk,
                CanSit = false,
                CanLay = false,
                CanRecycle = true,
                CanTrade = true,
                CanGroup = true,
                CanSell = true,
                UsagePolicy = usage,
                CustomParams = customParams,
                ExtraData = null,
            },
        };

        item.SetExtraData(null);
        item.SetPosition(x, y);
        item.SetPositionZ(Altitude.Zero);
        item.SetRotation(Rotation.North);
        item.SetLogic(logic(_room.StuffData, new RoomFloorItemContext(_room.Harness.Room, item)));

        _room.Harness.State.ItemsById.Add(item);
        _room.Map.AddItem(item);

        return item;
    }
}
