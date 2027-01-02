using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Pets;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Bot;
using Turbo.Rooms.Object.Avatars.Pet;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// User Performs Action on the actions that are a posture or sleep, as Habbo fired a lone box
/// set to each while one user went through the same steps (official client capture 2026-12-14,
/// room WIRED TEST, 1/1 each): Sit on sitting down on the floor or a chair, Stand whenever a
/// sit or a lay ended, Lay on lying down in a bed, Idle on falling asleep, Awake on waking up;
/// nothing for a button asking for the posture already held, for stand on a chair or sit in a
/// bed (Habbo changed nothing), or for a second request to sleep. Ours fired Sit and Stand from
/// the buttons only, every time they were pressed, Idle on every request and never Awake or Lay.
/// A bot fires it as a user does and a pet never does (same room and day, 1/1 each).
/// </summary>
public sealed class WiredPerformsActionPostureTests
{
    private const int USER = 1;
    private const int BOX = 10;
    private const int CREATURE = 30;

    private readonly WiredRoom _room = new(10, 10);
    private readonly RoomPlayerAvatar _user;
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    private ActionContext User => _room.ContextFor(USER);

    public WiredPerformsActionPostureTests()
    {
        _room.AddFloorItem(20, 4, 4, canWalk: false, canSit: true);
        _room.AddFloorItem(21, 6, 4, canWalk: false, canLay: true);
        _room.AddFloorItem(22, 1, 6, canWalk: false, canSit: true);
        _user = _room.Enter(USER, 2, 2);
    }

    [Theory]
    [InlineData(WiredAvatarActionType.Sit, new[] { "sit button", "onto the chair" })]
    [InlineData(
        WiredAvatarActionType.Stand,
        new[] { "stand button", "off the chair", "off the bed" }
    )]
    [InlineData(WiredAvatarActionType.Lay, new[] { "into the bed" })]
    [InlineData(WiredAvatarActionType.Sleep, new[] { "sleep" })]
    [InlineData(WiredAvatarActionType.Awake, new[] { "wave" })]
    public async Task The_box_fires_on_the_steps_habbo_fired_it_on(
        WiredAvatarActionType action,
        string[] fired
    )
    {
        var trigger = _room.AddBox<WiredTriggerHabboPerformsAction>(
            BOX,
            0,
            0,
            "wf_trg_user_performs_action"
        );
        (await _room.SaveAsync<UpdateTriggerMessage>(BOX, intParams: [(int)action]))
            .Should()
            .BeTrue();
        await StartAsync();

        var steps = new (string Name, Func<Task> Run)[]
        {
            ("sit button", () => PostureAsync(AvatarPostureType.Sit)),
            ("sit button again", () => PostureAsync(AvatarPostureType.Sit)),
            ("stand button", () => PostureAsync(AvatarPostureType.Stand)),
            ("stand button again", () => PostureAsync(AvatarPostureType.Stand)),
            ("onto the chair", () => WalkToAsync(4, 4)),
            ("stand button on the chair", () => PostureAsync(AvatarPostureType.Stand)),
            ("off the chair", () => WalkToAsync(4, 5)),
            ("into the bed", () => WalkToAsync(6, 4)),
            ("sit button in the bed", () => PostureAsync(AvatarPostureType.Sit)),
            ("off the bed", () => WalkToAsync(6, 5)),
            ("sleep", () => ExpressAsync(AvatarExpressionType.Idle)),
            ("sleep again", () => ExpressAsync(AvatarExpressionType.Idle)),
            ("wave", () => ExpressAsync(AvatarExpressionType.Wave)),
        };
        var firedOn = new List<string>();

        foreach (var (name, run) in steps)
        {
            var before = trigger.GetState();

            await run();
            await TickAsync(2);

            if (trigger.GetState() != before)
                firedOn.Add(name);
        }

        firedOn.Should().Equal(fired);
    }

    // The editor's action 67 has no label; the client does its own "67" gesture under that number.
    // Ours took it for the jump.
    [Fact]
    public async Task Action_67_is_the_67_gesture_and_not_the_jump()
    {
        var trigger = _room.AddBox<WiredTriggerHabboPerformsAction>(
            BOX,
            0,
            0,
            "wf_trg_user_performs_action"
        );
        (await _room.SaveAsync<UpdateTriggerMessage>(BOX, intParams: [67])).Should().BeTrue();
        await StartAsync();
        var before = trigger.GetState();

        await ExpressAsync(AvatarExpressionType.Jump);
        await TickAsync(2);
        trigger.GetState().Should().Be(before);

        await ExpressAsync(AvatarExpressionType.Expression67);
        await TickAsync(2);
        trigger.GetState().Should().NotBe(before);
    }

    // Bot Moves To Furni walked bot Robbie onto a chair, into a bed, onto another chair and back
    // to the first, the box set to the step's action: each flashed with the bot's posture update.
    [Theory]
    [InlineData(WiredAvatarActionType.Sit, "onto the chair")]
    [InlineData(WiredAvatarActionType.Lay, "into the bed")]
    [InlineData(WiredAvatarActionType.Stand, "out of the bed onto the other chair")]
    [InlineData(WiredAvatarActionType.Stand, "to the first chair")]
    public async Task A_bot_fires_the_box_where_habbo_fired_it(
        WiredAvatarActionType action,
        string step
    )
    {
        var walk = await WalkThroughAsync(AddBot(), action);

        walk.Where(x => x.Fired).Select(x => x.Step).Should().Contain(step);
    }

    // A dog sitting, lying down and standing up after either never flashed a box set to Sit, Lay
    // or Stand; the owner sitting down in the same run did.
    [Theory]
    [InlineData(WiredAvatarActionType.Sit)]
    [InlineData(WiredAvatarActionType.Lay)]
    [InlineData(WiredAvatarActionType.Stand)]
    public async Task A_pet_never_fires_the_box(WiredAvatarActionType action)
    {
        var walk = await WalkThroughAsync(AddPet(), action);

        walk.Select(x => x.Posture)
            .Should()
            .Equal(
                AvatarPostureType.Sit,
                AvatarPostureType.Lay,
                AvatarPostureType.Sit,
                AvatarPostureType.Sit
            );
        walk.Should().NotContain(x => x.Fired);
    }

    private async Task<List<(string Step, AvatarPostureType Posture, bool Fired)>> WalkThroughAsync(
        IRoomAvatar avatar,
        WiredAvatarActionType action
    )
    {
        var trigger = _room.AddBox<WiredTriggerHabboPerformsAction>(
            BOX,
            0,
            0,
            "wf_trg_user_performs_action"
        );
        (await _room.SaveAsync<UpdateTriggerMessage>(BOX, intParams: [(int)action]))
            .Should()
            .BeTrue();
        await StartAsync();

        var steps = new (string Name, int X, int Y)[]
        {
            ("onto the chair", 4, 4),
            ("into the bed", 6, 4),
            ("out of the bed onto the other chair", 1, 6),
            ("to the first chair", 4, 4),
        };
        var walk = new List<(string, AvatarPostureType, bool)>();

        foreach (var (name, x, y) in steps)
        {
            var before = trigger.GetState();

            await WalkToAsync(avatar, x, y);
            await TickAsync(2);

            walk.Add((name, RoomAvatarModule.PostureOf(avatar), trigger.GetState() != before));
        }

        return walk;
    }

    private RoomBotAvatar AddBot()
    {
        var bot = new RoomBotAvatar
        {
            ObjectId = CREATURE,
            BotId = CREATURE,
            OwnerId = USER,
            OwnerName = "owner",
            RoomId = 1,
            Skills = [],
        };

        bot.SetName("Robbie");
        bot.SetPosition(8, 8);
        _room.Harness.State.AvatarsByObjectId[CREATURE] = bot;
        _room.Harness.State.AvatarsByBotId[CREATURE] = CREATURE;
        _room.Harness.State.Bots.Add(bot);
        _room.Map.AddAvatar(bot, false);

        return bot;
    }

    private RoomPetAvatar AddPet()
    {
        var pet = RoomPetAvatar.FromSnapshot(
            CREATURE,
            new PetSnapshot
            {
                Id = CREATURE,
                OwnerId = USER,
                OwnerName = "owner",
                RoomId = null,
                Name = "PuppyFace",
                Figure = new PetFigureSnapshot
                {
                    TypeId = PetTypes.DOG,
                    PaletteId = 0,
                    Color = "FFFFFF",
                    BreedId = 0,
                    CustomParts = [],
                },
                Level = 2,
                Experience = 0,
                Energy = 100,
                Nutrition = 100,
                Respect = 0,
                RarityLevel = 0,
                HasSaddle = false,
                AnyoneCanRide = false,
                HasBreedingPermission = false,
                X = 8,
                Y = 8,
                Z = 0,
                Rotation = 0,
                CreatedAtUtc = DateTime.UtcNow,
                WateredAtUtc = DateTime.UtcNow,
                HarvestedAtUtc = null,
            }
        );
        pet.SetPosition(8, 8);

        var state = _room.Harness.State;

        state.AvatarsByObjectId[pet.ObjectId] = pet;
        state.AvatarsByPetId[pet.PetId] = pet.ObjectId;
        state.Pets.Add(pet);
        _room.Map.AddAvatar(pet, false);

        return pet;
    }

    private async Task WalkToAsync(IRoomAvatar avatar, int x, int y)
    {
        (await _room.Harness.Module<RoomAvatarModule>().WalkAvatarToAsync(avatar, x, y, Ct))
            .Should()
            .BeTrue();

        for (var tick = 0; tick < 30 && (avatar.IsWalking || avatar.NeedsInvoke); tick++)
        {
            _now += 1_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
        }

        (avatar.X, avatar.Y).Should().Be((x, y));
    }

    private async Task PostureAsync(AvatarPostureType posture) =>
        await _room.Harness.Room.SetAvatarPostureAsync(User, posture, Ct);

    private async Task ExpressAsync(AvatarExpressionType expression) =>
        await _room.Harness.Room.SetAvatarExpressionAsync(User, expression, Ct);

    private async Task WalkToAsync(int x, int y)
    {
        (await _room.Harness.Room.WalkAvatarToAsync(User, x, y, Ct)).Should().BeTrue();

        for (var tick = 0; tick < 30 && (_user.IsWalking || _user.NeedsInvoke); tick++)
        {
            _now += 1_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
        }

        (_user.X, _user.Y).Should().Be((x, y));
    }

    private async Task StartAsync()
    {
        await Wired.OnRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [_room.Map.ToIdx(0, 0)],
            },
            Ct
        );
        await TickAsync(1);
    }

    private async Task TickAsync(int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            _now += 1_000;
            await Wired.ProcessWiredAsync(_now, dormant: false, Ct);
        }
    }
}
