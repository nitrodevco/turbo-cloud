using FluentAssertions;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Action;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Game;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The tag games (<c>docs/room-games.md</c>): ice tag, roller skating and bunny run. A player on
/// a field skates in its game; a game with a pole in the room has a tagger for each, the first on
/// the field first, who tags by looking at the skater beside them. Nothing of them was built; the
/// rules are Arcturus Morningstar's. At first a game without a pole had a tagger too, even roller
/// skating, which has no pole to put down.
/// </summary>
public sealed class TagGameTests
{
    private const string ICE = "38,39,45,46,1";
    private const string ROLLER = "55,56,57,58,2";
    private const string BUNNY = "0,0,68,68,3";
    private const int POLE = 40;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(12, 10, avatarContexts: true);
    private long _avatarNow;

    private RoomTagSystem Tag => _room.Harness.Module<RoomTagSystem>();

    public TagGameTests()
    {
        // Ice on x 3 to 6, y 2 to 5.
        AddField(20, 3, 2, ICE);
        AddField(21, 5, 2, ICE);
        AddField(22, 3, 4, ICE);
        AddField(23, 5, 4, ICE);
    }

    [Fact]
    public async Task Without_a_pole_everyone_on_the_ice_skates_and_nobody_can_tag()
    {
        AddPole(POLE, 8, 8, "3");
        var first = _room.Enter(1, 2, 2);
        var second = _room.Enter(2, 2, 3);

        await WalkToAsync(first, 3, 2);
        await WalkToAsync(second, 3, 3);

        (first.EffectId, second.EffectId).Should().Be((38, 38), "the bunny run's pole is not its");
        (Tag.IsTagger(first.ObjectId), Tag.IsTagger(second.ObjectId)).Should().Be((false, false));
        (await Tag.TagAsync(_room.ContextFor(first), 3, 3, Ct)).Should().BeFalse();

        await WalkToAsync(first, 2, 2);
        await RunAsync(0);

        second.EffectId.Should().Be(38, "nobody takes a place there is not");
    }

    [Fact]
    public async Task A_pole_put_down_among_skaters_makes_the_longest_one_it()
    {
        var first = _room.Enter(1, 2, 2);
        var second = _room.Enter(2, 2, 3);
        await WalkToAsync(first, 3, 2);
        await WalkToAsync(second, 3, 3);

        await AddPole(POLE, 8, 8, "1").Logic.OnPlaceAsync(_room.ContextFor(first), Ct);

        (first.EffectId, second.EffectId).Should().Be((45, 38));
    }

    [Fact]
    public async Task The_first_on_the_ice_is_it_and_the_next_skates()
    {
        AddPole(POLE, 8, 8, "1");
        var first = _room.Enter(1, 2, 2);
        var second = _room.Enter(2, 2, 4);

        await WalkToAsync(first, 3, 2);
        await WalkToAsync(second, 3, 4);

        (first.EffectId, second.EffectId).Should().Be((45, 38));
        (Tag.IsTagger(first.ObjectId), Tag.IsTagger(second.ObjectId)).Should().Be((true, false));

        await WalkToAsync(first, 4, 3);

        first.EffectId.Should().Be(45, "a step from one tile of the ice to another keeps it on");
    }

    [Fact]
    public async Task A_tagger_who_looks_at_the_skater_beside_them_hands_the_tag_on()
    {
        var pole = AddPole(POLE, 8, 8, "1");
        var first = _room.Enter(1, 2, 2);
        var second = _room.Enter(2, 2, 3);
        var heard = new Recorder();
        using var registration = _room.Harness.EventListeners.Register([heard]);
        await WalkToAsync(first, 3, 2);
        await WalkToAsync(second, 3, 3);

        await _room.Harness.Room.LookToAsync(_room.ContextFor(second), 3, 2, Ct);

        Tag.IsTagger(first.ObjectId).Should().BeTrue("a skater tags nobody");

        await _room.Harness.Room.LookToAsync(_room.ContextFor(first), 3, 3, Ct);

        (first.EffectId, second.EffectId).Should().Be((38, 45));
        (Tag.IsTagger(first.ObjectId), Tag.IsTagger(second.ObjectId)).Should().Be((false, true));
        StateOf(pole).Should().Be("1");
        heard
            .Events.OfType<TagHandedEvent>()
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new
                {
                    TagGameId = 1,
                    TaggerId = first.ObjectId,
                    TaggedId = second.ObjectId,
                }
            );

        await RunAsync(FurnitureTagPoleLogic.FLASH_MS);

        StateOf(pole).Should().Be("0");
    }

    // The timer that puts the light out goes with the pickup, and with the room that unloads.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_lit_pole_is_out_once_picked_up_or_when_its_room_loads(bool pickedUp)
    {
        var pole = AddPole(POLE, 8, 8, "1");
        await ((FurnitureTagPoleLogic)pole.Logic).FlashAsync();

        StateOf(pole).Should().Be("1");

        if (pickedUp)
            await pole.Logic.OnPickupAsync(ActionContext.CreateForSystem(1), Ct);
        else
            await pole.Logic.OnAttachAsync(Ct);

        StateOf(pole).Should().Be("0");
        pole.ExtraData.GetJsonString().Should().NotContain("\"Data\":\"1\"");
    }

    [Fact]
    public async Task A_look_from_further_than_one_tile_tags_nobody()
    {
        AddPole(POLE, 8, 8, "1");
        var first = _room.Enter(1, 2, 2);
        var second = _room.Enter(2, 2, 4);
        await WalkToAsync(first, 3, 2);
        await WalkToAsync(second, 3, 4);

        (await Tag.TagAsync(_room.ContextFor(first), 3, 4, Ct)).Should().BeFalse();

        Tag.IsTagger(first.ObjectId).Should().BeTrue();
    }

    [Fact]
    public async Task Stepping_off_the_ice_takes_the_effect_off_and_the_longest_skater_is_it()
    {
        AddPole(POLE, 8, 8, "1");
        var first = _room.Enter(1, 2, 2);
        var second = _room.Enter(2, 2, 4);
        await WalkToAsync(first, 3, 2);
        await WalkToAsync(second, 3, 4);

        await WalkToAsync(first, 2, 2);
        await RunAsync(0);

        first.EffectId.Should().Be(0);
        Tag.GameOf(first.ObjectId).Should().BeNull();
        (Tag.IsTagger(second.ObjectId), second.EffectId).Should().Be((true, 45));
    }

    [Fact]
    public async Task A_player_who_leaves_the_room_gives_their_place_up()
    {
        var first = _room.Enter(1, 2, 2);
        await WalkToAsync(first, 3, 2);

        await Tag.OnRoomEventAsync(
            new PlayerLeftEvent
            {
                RoomId = _room.Harness.Room.RoomId,
                CausedBy = _room.ContextFor(first),
                ObjectId = first.ObjectId,
                PlayerId = first.PlayerId,
            },
            Ct
        );

        Tag.GameOf(first.ObjectId).Should().BeNull();
    }

    [Fact]
    public async Task Each_pole_is_a_taggers_place_and_a_tag_hands_the_taggers_own_over()
    {
        AddPole(POLE, 8, 8, "1");
        AddPole(POLE + 1, 9, 8, "1");
        var first = _room.Enter(1, 2, 2);
        var second = _room.Enter(2, 2, 3);
        var third = _room.Enter(3, 2, 4);
        await WalkToAsync(first, 3, 2);
        await WalkToAsync(second, 3, 3);
        await WalkToAsync(third, 3, 4);

        new[] { first, second, third }
            .Select(x => Tag.IsTagger(x.ObjectId))
            .Should()
            .Equal(true, true, false);

        await _room.Harness.Room.LookToAsync(_room.ContextFor(second), 3, 4, Ct);

        new[] { first, second, third }
            .Select(x => Tag.IsTagger(x.ObjectId))
            .Should()
            .Equal(true, false, true);
    }

    [Fact]
    public async Task Picking_the_last_pole_up_leaves_nobody_it()
    {
        var pole = AddPole(POLE, 8, 8, "1");
        var first = _room.Enter(1, 2, 2);
        await WalkToAsync(first, 3, 2);

        first.EffectId.Should().Be(45);

        await pole.Logic.OnPickupAsync(_room.ContextFor(first), Ct);

        (Tag.IsTagger(first.ObjectId), first.EffectId).Should().Be((false, 38));
    }

    [Fact]
    public async Task A_tagger_whose_pole_is_picked_up_takes_another_that_is_free()
    {
        var held = AddPole(POLE, 8, 8, "1");
        AddPole(POLE + 1, 9, 8, "1");
        var first = _room.Enter(1, 2, 2);
        await WalkToAsync(first, 3, 2);

        await held.Logic.OnPickupAsync(_room.ContextFor(first), Ct);

        (Tag.IsTagger(first.ObjectId), first.EffectId).Should().Be((true, 45));
    }

    [Fact]
    public async Task Picking_a_pole_up_leaves_as_many_taggers_as_poles()
    {
        AddPole(POLE, 8, 8, "1");
        var second = AddPole(POLE + 1, 9, 8, "1");
        var first = _room.Enter(1, 2, 2);
        var other = _room.Enter(2, 2, 3);
        await WalkToAsync(first, 3, 2);
        await WalkToAsync(other, 3, 3);

        await second.Logic.OnPickupAsync(_room.ContextFor(first), Ct);

        (Tag.IsTagger(first.ObjectId), Tag.IsTagger(other.ObjectId)).Should().Be((true, false));
        other.EffectId.Should().Be(38);
    }

    [Fact]
    public async Task Roller_skating_has_no_tagger()
    {
        AddField(30, 8, 2, ROLLER);
        AddPole(POLE, 8, 8, "1");
        var first = _room.Enter(1, 7, 2);
        var second = _room.Enter(2, 7, 3);

        await WalkToAsync(first, 8, 2);
        await WalkToAsync(second, 8, 3);

        (first.EffectId, second.EffectId).Should().Be((55, 55));
        (Tag.IsTagger(first.ObjectId), Tag.IsTagger(second.ObjectId)).Should().Be((false, false));
    }

    [Fact]
    public async Task Bunny_runs_runners_wear_nothing_and_its_tagger_the_bunny()
    {
        AddField(30, 8, 2, BUNNY);
        AddPole(POLE, 8, 8, "3");
        var first = _room.Enter(1, 7, 2);
        var second = _room.Enter(2, 7, 3);
        await WalkToAsync(first, 8, 2);
        await WalkToAsync(second, 8, 3);

        (first.EffectId, second.EffectId).Should().Be((68, 0));

        await _room.Harness.Room.LookToAsync(_room.ContextFor(first), 8, 3, Ct);

        (first.EffectId, second.EffectId).Should().Be((0, 68));
    }

    [Fact]
    public async Task A_skater_who_walks_from_one_games_field_onto_anothers_skates_in_that_one()
    {
        AddField(30, 7, 2, ROLLER);
        var first = _room.Enter(1, 5, 2);
        await WalkToAsync(first, 6, 2);

        await WalkToAsync(first, 7, 2);
        await RunAsync(0);

        (Tag.GameOf(first.ObjectId), first.EffectId).Should().Be((2, 55));
    }

    [Theory]
    [InlineData("es_skating_ice", FurnitureTagFieldLogic.LOGIC_NAME)]
    [InlineData("val11_floor", FurnitureTagFieldLogic.LOGIC_NAME)]
    [InlineData("easter11_grasspatch", FurnitureTagFieldLogic.LOGIC_NAME)]
    [InlineData("es_tagging", FurnitureTagPoleLogic.LOGIC_NAME)]
    [InlineData("easter11_tag", FurnitureTagPoleLogic.LOGIC_NAME)]
    [InlineData("easter11_basket", null)]
    public void Tag_furni_have_the_logic_of_their_class(string className, string? logic) =>
        GameFurniture.LogicOf(className).Should().Be(logic);

    [Fact]
    public async Task Being_tagged_on_the_ice_and_the_minutes_skated_count_for_the_skater()
    {
        AddPole(POLE, 8, 8, "1");
        var first = _room.Enter(1, 2, 2);
        var second = _room.Enter(2, 2, 3);
        await WalkToAsync(first, 3, 2);
        await WalkToAsync(second, 3, 3);

        await _room.Harness.Room.LookToAsync(_room.ContextFor(first), 3, 3, Ct);

        Facts().Should().Equal((102, AchievementSources.ROOM_GAME_ACTION, "tagb", 1L));

        await RunAsync(150_000);
        await WalkToAsync(second, 2, 3);

        Facts().Should().Contain((102, AchievementSources.ROOM_GAME_ACTION, "tagc", 2L));
    }

    [Fact]
    public async Task The_minutes_on_the_rink_count_for_roller_skating()
    {
        AddField(30, 8, 2, ROLLER);
        var skater = _room.Enter(1, 7, 2);
        await WalkToAsync(skater, 8, 2);

        await RunAsync(60_000);
        await WalkToAsync(skater, 7, 2);

        Facts().Should().Equal((101, AchievementSources.ROOM_GAME_ACTION, "rbtagc", 1L));
    }

    [Theory]
    [InlineData(ICE, "taga", 5)]
    [InlineData(ROLLER, "rbtaga", 1)]
    [InlineData(BUNNY, "rbbunnytag", 1)]
    public async Task A_field_tile_put_down_counts_the_games_tiles_for_the_rooms_owner(
        string customParams,
        string record,
        int tiles
    )
    {
        AddField(30, 8, 6, customParams);

        await _room.FloorItem(30).Logic.OnPlaceAsync(ActionContext.CreateForSystem(7), Ct);

        Facts().Should().Equal((1, AchievementSources.ROOM_GAME_FURNI, record, (long)tiles));
    }

    private List<(int Player, string Source, string Value, long Amount)> Facts() =>
        [
            .. _room
                .Harness.Fakes.Log.Of("Record")
                .Select(x =>
                    (Player: ((PlayerId)x.Args[1]!).Value, Fact: (AchievementFact)x.Args[2]!)
                )
                .Select(x => (x.Player, x.Fact.Source, x.Fact.Value, x.Fact.Amount)),
        ];

    private void AddField(int id, int x, int y, string customParams) =>
        _room.AddFloorItem(
            id,
            x,
            y,
            FurnitureTagFieldLogic.LOGIC_NAME,
            customParams: customParams,
            totalStates: 1,
            width: 2,
            length: 2,
            createLogic: (s, c) => new FurnitureTagFieldLogic(s, c)
        );

    private IRoomFloorItem AddPole(int id, int x, int y, string customParams) =>
        _room.AddFloorItem(
            id,
            x,
            y,
            FurnitureTagPoleLogic.LOGIC_NAME,
            canWalk: false,
            customParams: customParams,
            createLogic: (s, c) => new FurnitureTagPoleLogic(s, c)
        );

    private static string StateOf(IRoomFloorItem item) => item.Logic.StuffData.GetLegacyString();

    private async Task RunAsync(int ms)
    {
        _room.Clock.AdvanceMs(ms);
        await _room
            .Harness.Module<RoomTimerSystem>()
            .ProcessTimersAsync(_room.Harness.Room.NowMs(), Ct);
    }

    private async Task WalkToAsync(RoomPlayerAvatar avatar, int x, int y)
    {
        (await _room.Harness.Room.WalkAvatarToAsync(_room.ContextFor(avatar), x, y, Ct))
            .Should()
            .BeTrue();

        for (var tick = 0; tick < 30 && avatar.IsWalking; tick++)
        {
            _avatarNow += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_avatarNow, Ct);
            await RunAsync(0);
        }
    }

    private sealed class Recorder : IRoomEventListener
    {
        public List<RoomEvent> Events { get; } = [];

        public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
        {
            Events.Add(evt);

            return Task.CompletedTask;
        }
    }
}
