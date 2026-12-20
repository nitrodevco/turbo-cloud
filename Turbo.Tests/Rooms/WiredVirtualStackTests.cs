using System.Reflection;
using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Virtual wired: a stack of boxes that stand on no tile runs as a placed one does, on the
/// furni of the room, while the room holds no wired furni and no client is told of a box.
/// </summary>
public sealed class WiredVirtualStackTests
{
    private const int SWITCH = 60;
    private const int LAMP = 61;
    private const int AVATAR = 1;
    private const int PLAYER = 100 + AVATAR;
    private const int STACK_A = -1;
    private const int STACK_B = -2;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(12, 14);
    private long _wiredNow = 10_000;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    private RoomFurniModule Furni => _room.Harness.Module<RoomFurniModule>();

    public WiredVirtualStackTests()
    {
        _room.Harness.Fakes.Handlers["CreateFloorItem"] = call =>
        {
            var item = new RoomFloorItem
            {
                ObjectId = (RoomObjectId)call.Args[0]!,
                OwnerId = (PlayerId)call.Args[1]!,
                OwnerName = string.Empty,
                Definition = (FurnitureDefinitionSnapshot)call.Args[2]!,
            };

            item.SetExtraData(null);

            return item;
        };
    }

    [Fact]
    public async Task A_virtual_stack_runs_on_the_rooms_furni_with_no_wired_furni_placed()
    {
        _room.Enter(AVATAR, 5, 9);
        AddSwitch(6, 9);
        var lamp = _room.AddFloorItem(LAMP, 8, 9, canWalk: false);
        var trigger = await AddVirtualAsync(STACK_A, "wf_trg_state_changed");
        var effect = await AddVirtualAsync(STACK_A, "wf_act_toggle_state");
        await SaveFurniIsUsedAsync(trigger, SWITCH);
        await SaveToggleAsync(effect, LAMP);
        await RunWiredAsync();
        var before = _room.Harness.Fakes.SentToRoom<IComposer>().Count();

        await UseSwitchAsync();
        await RunWiredAsync();

        lamp.Logic.GetState().Should().Be(1, "the virtual stack toggled it");
        Furni.Items.Should().NotContain(x => x.Logic is IWiredBox, "no wired furni was placed");
        Furni.Items.Select(x => x.ObjectId.Value).Should().BeEquivalentTo([SWITCH, LAMP]);
        _room
            .Harness.Fakes.SentToRoom<IComposer>()
            .Skip(before)
            .OfType<ObjectsDataUpdateMessageComposer>()
            .SelectMany(x => x.StuffDatas.Select(s => s.Item1.Value))
            .Should()
            .NotContain(id => FurniIdBands.IsVirtual(id), "no client holds a virtual box to flash");
    }

    [Fact]
    public async Task A_virtual_antenna_carries_a_signal_between_two_virtual_stacks()
    {
        _room.Enter(AVATAR, 5, 9);
        AddSwitch(6, 9);
        var lamp = _room.AddFloorItem(LAMP, 8, 9, canWalk: false);
        var antenna = await AddVirtualAsync(STACK_A, "wf_antenna1");
        var trigger = await AddVirtualAsync(STACK_A, "wf_trg_state_changed");
        var send = await AddVirtualAsync(STACK_A, "wf_act_send_signal");
        var receive = await AddVirtualAsync(STACK_B, "wf_trg_recv_signal");
        var effect = await AddVirtualAsync(STACK_B, "wf_act_toggle_state");
        await SaveFurniIsUsedAsync(trigger, SWITCH);
        (
            await _room.SaveAsync<UpdateActionMessage>(
                send,
                intParams: [0, 0],
                stuffIds: [antenna],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                    [WiredFurniSourceType.SelectedItems],
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue("a virtual antenna is picked by its id");
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                receive,
                stuffIds: [antenna],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();
        await SaveToggleAsync(effect, LAMP);
        await RunWiredAsync();

        await UseSwitchAsync();
        await RunWiredAsync();

        lamp.Logic.GetState().Should().Be(1, "the signal reached the second stack");
    }

    [Fact]
    public async Task A_test_run_fires_a_virtual_trigger_and_what_ran_is_counted()
    {
        _room.Enter(AVATAR, 5, 9);
        AddSwitch(6, 9);
        var lamp = _room.AddFloorItem(LAMP, 8, 9, canWalk: false);
        var trigger = await AddVirtualAsync(STACK_A, "wf_trg_state_changed");
        var effect = await AddVirtualAsync(STACK_A, "wf_act_toggle_state");
        await SaveFurniIsUsedAsync(trigger, SWITCH);
        await SaveToggleAsync(effect, LAMP);
        await RunWiredAsync();

        Wired.GetVirtualActivity().Should().BeEmpty("nothing has run yet");
        Wired
            .QueueTestRun(ActionContext.CreateForPlayer(PLAYER, 1), effect)
            .Should()
            .BeFalse("an effect is no trigger to fire");
        Wired.QueueTestRun(ActionContext.CreateForPlayer(PLAYER, 1), trigger).Should().BeTrue();
        await RunWiredAsync();

        lamp.Logic.GetState().Should().Be(1, "the stack ran though nobody used the switch");
        Wired
            .GetVirtualActivity()
            .Select(x => (x.ItemId, x.Count))
            .Should()
            .BeEquivalentTo([(trigger, 1), (effect, 1)]);

        await UseSwitchAsync();
        await RunWiredAsync();

        Wired
            .GetVirtualActivity()
            .Should()
            .OnlyContain(x => x.Count == 2, "a real firing counts too");
        (await Wired.RemoveVirtualItemAsync(ActionContext.CreateForPlayer(PLAYER, 1), effect, Ct))
            .Should()
            .BeTrue();
        Wired.GetVirtualActivity().Select(x => x.ItemId).Should().Equal(trigger);
    }

    [Fact]
    public async Task A_removed_virtual_box_no_longer_runs()
    {
        _room.Enter(AVATAR, 5, 9);
        AddSwitch(6, 9);
        var lamp = _room.AddFloorItem(LAMP, 8, 9, canWalk: false);
        var trigger = await AddVirtualAsync(STACK_A, "wf_trg_state_changed");
        var effect = await AddVirtualAsync(STACK_A, "wf_act_toggle_state");
        await SaveFurniIsUsedAsync(trigger, SWITCH);
        await SaveToggleAsync(effect, LAMP);
        await RunWiredAsync();

        (await Wired.RemoveVirtualItemAsync(Owner, effect, Ct)).Should().BeTrue();
        await UseSwitchAsync();
        await RunWiredAsync();

        lamp.Logic.GetState().Should().Be(0);
        Furni.HasItemAnywhere(effect).Should().BeFalse();
    }

    [Fact]
    public async Task A_virtual_stack_calls_another_by_one_of_its_boxes()
    {
        _room.Enter(AVATAR, 5, 9);
        AddSwitch(6, 9);
        var lamp = _room.AddFloorItem(LAMP, 8, 9, canWalk: false);
        var trigger = await AddVirtualAsync(STACK_A, "wf_trg_state_changed");
        var call = await AddVirtualAsync(STACK_A, "wf_act_call_stacks");
        var called = await AddVirtualAsync(STACK_B, "wf_act_toggle_state");
        await SaveFurniIsUsedAsync(trigger, SWITCH);
        await SaveToggleAsync(called, LAMP);
        (
            await _room.SaveAsync<UpdateActionMessage>(
                call,
                stuffIds: [called],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue("a virtual box is picked by its id");
        await RunWiredAsync();

        await UseSwitchAsync();
        await RunWiredAsync();

        lamp.Logic.GetState().Should().Be(1, "the called stack is the one its box stands on");
    }

    [Fact]
    public async Task A_virtual_item_is_no_furni_to_move_use_or_act_on()
    {
        _room.Enter(AVATAR, 5, 9);
        AddSwitch(6, 9);
        var trigger = await AddVirtualAsync(STACK_A, "wf_trg_state_changed");
        var effect = await AddVirtualAsync(STACK_A, "wf_act_toggle_state");
        var other = await AddVirtualAsync(STACK_B, "wf_act_toggle_state");
        await SaveFurniIsUsedAsync(trigger, SWITCH);
        // A box that acts on furni, pointed at a virtual one.
        await SaveToggleAsync(effect, other);
        await RunWiredAsync();
        var state = OtherState();

        await UseSwitchAsync();
        await RunWiredAsync();
        var move = () => Furni.MoveFloorItemByIdAsync(Owner, other, 3, 3, null, Rotation.North, Ct);

        OtherState().Should().Be(state, "an effect on furni does not reach a virtual item");
        await move.Should()
            .ThrowAsync<Turbo.Logging.TurboException>("no packet names a virtual item as furni");
        Furni.TryGetItem(other, out _).Should().BeFalse();
        Furni.Items.Select(x => x.ObjectId.Value).Should().BeEquivalentTo([SWITCH]);
        FurniIdBands.IsVirtual(other).Should().BeTrue("a negative id reads as a wall item");

        int OtherState() =>
            Furni.TryGetItemAnywhere(other, out var item) ? item.Logic.GetState() : -1;
    }

    [Fact]
    public async Task The_virtual_wired_node_and_the_rooms_wired_rights_are_both_asked()
    {
        const int OWNER_AVATAR = 7;
        const int STAFF = 2;
        UseDefinitions();
        Enter(OWNER_AVATAR, 1, []);
        Enter(STAFF, STAFF, [PermissionNodes.Wired.VIRTUAL]);

        (await Room.AddVirtualWiredItemAsync(Owner, 0, TRIGGER_DEFINITION, null, Ct))
            .Should()
            .BeNull("the owner does not hold wired.virtual");
        (await Room.GetWiredStacksAsync(Owner, Ct)).Should().BeNull();
        (await Room.GetVirtualWiredActivityAsync(Owner, Ct)).Should().BeNull();
        (await Room.TestWiredTriggerAsync(Owner, 1, Ct)).Should().BeFalse();
        (await Room.AddVirtualWiredItemAsync(As(STAFF), 0, TRIGGER_DEFINITION, null, Ct))
            .Should()
            .BeNull("the node alone gives no right to this room's wired");
        Furni.OffMapItemCount.Should().Be(0);
    }

    [Fact]
    public async Task The_editor_lists_placed_and_virtual_stacks_and_builds_the_virtual_ones()
    {
        const int PLACED = 30;
        UseDefinitions();
        Enter(AVATAR, 1, [PermissionNodes.Wired.VIRTUAL]);
        _room.AddBox<Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions.WiredActionToggleItemState>(
            PLACED,
            2,
            3,
            "wf_act_toggle_state"
        );

        var trigger = await Room.AddVirtualWiredItemAsync(Owner, 0, TRIGGER_DEFINITION, null, Ct);
        var effect = await Room.AddVirtualWiredItemAsync(
            Owner,
            trigger!.StackId,
            EFFECT_DEFINITION,
            null,
            Ct
        );
        var antenna = await Room.AddVirtualWiredItemAsync(Owner, 0, ANTENNA_DEFINITION, null, Ct);
        var chair = await Room.AddVirtualWiredItemAsync(Owner, 0, CHAIR_DEFINITION, null, Ct);

        chair.Should().BeNull("only wired furni stands on a virtual stack");
        trigger.StackId.Should().BeNegative();
        antenna!.StackId.Should().NotBe(trigger.StackId, "stack 0 asks for a new one");

        var stacks = (await Room.GetWiredStacksAsync(Owner, Ct))!.Value;

        stacks
            .Select(x => (x.StackId, x.IsVirtual, x.X, x.Y))
            .Should()
            .Equal(
                (_room.Map.ToIdx(2, 3), false, 2, 3),
                (trigger.StackId, true, -1, -1),
                (antenna.StackId, true, -1, -1)
            );
        stacks[0]
            .Items.Select(x => (x.ItemId, x.WiredType))
            .Should()
            .Equal((PLACED, WiredType.Action));
        stacks[1]
            .Items.Select(x => (x.ItemId, x.WiredType))
            .Should()
            .Equal((trigger.ItemId, WiredType.Trigger), (effect!.ItemId, WiredType.Action));
        stacks[2].Items.Select(x => x.WiredType).Should().Equal(WiredType.None);

        // The effect goes below the trigger, then to the antenna's stack, then away.
        (await Room.MoveVirtualWiredItemAsync(Owner, effect.ItemId, trigger.StackId, -1, Ct))
            .Should()
            .BeTrue();
        ItemsOf(trigger.StackId).Should().Equal(effect.ItemId, trigger.ItemId);
        (await Room.MoveVirtualWiredItemAsync(Owner, effect.ItemId, antenna.StackId, 5, Ct))
            .Should()
            .BeTrue();
        ItemsOf(antenna.StackId).Should().Equal(antenna.ItemId, effect.ItemId);
        await RunWiredAsync();
        Wired.HasStack(antenna.StackId).Should().BeTrue("the box's new stack was compiled");
        (await Room.RemoveVirtualWiredItemAsync(Owner, effect.ItemId, Ct)).Should().BeTrue();
        (await Room.RemoveVirtualWiredItemAsync(Owner, PLACED, Ct))
            .Should()
            .BeFalse("a placed box is picked up, not removed here");
        ItemsOf(antenna.StackId).Should().Equal(antenna.ItemId);
        await RunWiredAsync();
        Wired.HasStack(antenna.StackId).Should().BeFalse();
        Furni.HasItem(PLACED).Should().BeTrue();

        List<int> ItemsOf(int stackId) =>
            [.. Furni.GetFloorItemsOnTile(stackId).Select(x => x.ObjectId.Value)];
    }

    [Fact]
    public async Task A_room_loaded_again_runs_the_virtual_stack_it_stored()
    {
        AddSwitch(6, 9);
        _room.AddFloorItem(LAMP, 8, 9, canWalk: false);
        var trigger = await AddVirtualAsync(STACK_A, "wf_trg_state_changed");
        var effect = await AddVirtualAsync(STACK_A, "wf_act_toggle_state");
        var gone = await AddVirtualAsync(STACK_B, "wf_act_toggle_state");
        await SaveFurniIsUsedAsync(trigger, SWITCH);
        await SaveToggleAsync(effect, LAMP);
        (await Wired.RemoveVirtualItemAsync(Owner, gone, Ct)).Should().BeTrue();
        var (saved, removed) = Wired.TakeVirtualItemChanges();

        saved
            .Select(x => (x.ItemId, x.StackId))
            .Should()
            .Equal((trigger, STACK_A), (effect, STACK_A));
        removed.Should().Equal(gone);
        Wired.TakeVirtualItemChanges().Saved.Should().BeEmpty("nothing changed since");

        // Through the table and back, then into the room as it loads again.
        using var world = new FurnitureWorld();
        world.AddPlayer(1, "owner");
        world.AddRoom(1, 1);
        foreach (var definitionId in saved.Select(x => x.DefinitionId).Distinct())
            world.AddDefinition(definitionId, "wired", _logicByDefinition[definitionId]);
        var db = world.Db;
        var persistence = NewPersistence(db);
        await persistence.EnqueueVirtualWiredItemsAsync([.. saved, StoredAs(gone)], [], Ct);
        await persistence.FlushNowAsync(Ct);
        await persistence.EnqueueVirtualWiredItemsAsync([], removed, Ct);
        await persistence.FlushNowAsync(Ct);
        var stored = await NewPersistence(db).LoadVirtualWiredItemsAsync(Ct);

        stored.Should().BeEquivalentTo(saved, x => x.WithStrictOrdering());

        var again = new WiredVirtualStackTests();
        again.UseDefinitions();
        again._room.Harness.Fakes.Handlers["LoadVirtualWiredItemsAsync"] = _ =>
            Task.FromResult(stored);
        again._room.Enter(AVATAR, 5, 9);
        again.AddSwitch(6, 9);
        var lamp = again._room.AddFloorItem(LAMP, 8, 9, canWalk: false);
        await again.Wired.EnsureVirtualItemsLoadedAsync(Ct);
        await again.RunWiredAsync();

        await again.UseSwitchAsync();
        await again.RunWiredAsync();

        lamp.Logic.GetState()
            .Should()
            .Be(1, "the stored boxes came back with what they were saved as");
        again
            .Wired.TakeVirtualItemChanges()
            .Saved.Should()
            .BeEmpty("a box read back is not a change");

        VirtualWiredItemSnapshot StoredAs(int itemId) =>
            saved[0] with
            {
                ItemId = itemId,
                StackId = STACK_B,
            };
    }

    private const int TRIGGER_DEFINITION = 5001;
    private const int EFFECT_DEFINITION = 5002;
    private const int ANTENNA_DEFINITION = 5003;
    private const int CHAIR_DEFINITION = 5004;

    private static readonly Dictionary<int, string> _logicByDefinition = new()
    {
        [TRIGGER_DEFINITION] = "wf_trg_state_changed",
        [EFFECT_DEFINITION] = "wf_act_toggle_state",
        [ANTENNA_DEFINITION] = "wf_antenna1",
        [CHAIR_DEFINITION] = "default_floor",
    };

    private Turbo.Primitives.Rooms.Grains.IRoomGrain Room => _room.Harness.Room;

    private static ActionContext Owner => As(1);

    private static ActionContext As(int playerId) =>
        ActionContext.CreateForPlayer((PlayerId)playerId, 1);

    /// <summary>Room 1's persistence grain over a database.</summary>
    private static Turbo.Primitives.Rooms.Grains.IRoomPersistenceGrain NewPersistence(SqliteDb db)
    {
        var grain = GrainHarness.Create(
            typeof(Turbo.Rooms.Grains.RoomGrain).Assembly,
            "Turbo.Rooms.Grains.RoomPersistenceGrain",
            new Fakes(),
            db
        );
        var state = grain
            .GetType()
            .GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(grain)!;

        RoomHarness.SetMember(state, "RoomId", (Turbo.Primitives.Rooms.RoomId)1);

        return (Turbo.Primitives.Rooms.Grains.IRoomPersistenceGrain)grain;
    }

    /// <summary>The hotel's definitions, as the room asks for them by id.</summary>
    private void UseDefinitions()
    {
        var registry = new PermissionRegistry([new CorePermissionNodeSource()]);

        _room.Harness.Fakes.Handlers["get_Current"] = call =>
            call.Interface == typeof(IPermissionRegistryProvider) ? registry : Fakes.NotHandled;
        _room.Harness.Fakes.Handlers["TryGetDefinition"] = call =>
            call.Interface == typeof(IFurnitureDefinitionProvider)
            && _logicByDefinition.TryGetValue((int)call.Args[0]!, out var logicName)
                ? WiredRoom
                    .NewFloorItem(0, 0, 0, logicName, definitionId: (int)call.Args[0]!)
                    .Definition
                : null;
    }

    /// <summary>A player standing in the room with these permission nodes (player 1 owns it).</summary>
    private void Enter(int avatarId, int playerId, string[] nodes) =>
        _room
            .Enter(avatarId, avatarId, 1, playerId: playerId)
            .SetPermissions(ResolvedPermissionsSnapshot.EMPTY with { Granted = [.. nodes] });

    private async Task<int> AddVirtualAsync(int stackId, string logicName)
    {
        var definition = WiredRoom
            .NewFloorItem(0, 0, 0, logicName, definitionId: DefinitionOf(logicName))
            .Definition;
        var item = await Wired.AddVirtualItemAsync(stackId, definition, ownerId: 1, Ct);

        item.Should().NotBeNull();

        return item!.ObjectId.Value;
    }

    private static int DefinitionOf(string logicName) =>
        _logicByDefinition.FirstOrDefault(x => x.Value == logicName) is { Key: > 0 } known
            ? known.Key
            : 5000;

    private async Task SaveFurniIsUsedAsync(int boxId, int furniId) =>
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                boxId,
                stuffIds: [furniId],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

    private async Task SaveToggleAsync(int boxId, int furniId) =>
        (
            await _room.SaveAsync<UpdateActionMessage>(
                boxId,
                intParams: [0],
                stuffIds: [furniId],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

    private Task UseSwitchAsync() =>
        _room.Harness.Room.UseItemByIdAsync(
            ActionContext.CreateForPlayer(PLAYER, 1),
            SWITCH,
            param: -1,
            Ct
        );

    private async Task RunWiredAsync()
    {
        for (var i = 0; i < 10; i++)
        {
            _wiredNow += 50;
            await Wired.ProcessWiredAsync(_wiredNow, dormant: false, Ct);
        }
    }

    private IRoomFloorItem AddSwitch(int x, int y) =>
        _room.AddFloorItem(
            SWITCH,
            x,
            y,
            FurnitureFloorSwitchLogic.LOGIC_NAME,
            canWalk: false,
            createLogic: (_, ctx) =>
                _room.Harness.LogicProvider.CreateLogicInstance(
                    FurnitureFloorSwitchLogic.LOGIC_NAME,
                    ctx
                ),
            totalStates: 2,
            className: "wf_floor_switch1"
        );
}
