using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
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
            .OnlyContain(id => id > 0, "no client holds a virtual box to flash");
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

        (await Wired.RemoveVirtualItemAsync(effect, Ct)).Should().BeTrue();
        await UseSwitchAsync();
        await RunWiredAsync();

        lamp.Logic.GetState().Should().Be(0);
        Furni.HasItem(effect).Should().BeFalse();
    }

    private async Task<int> AddVirtualAsync(int stackId, string logicName)
    {
        var definition = WiredRoom.NewFloorItem(0, 0, 0, logicName, definitionId: 5000).Definition;
        var item = await Wired.AddVirtualItemAsync(stackId, definition, ownerId: 1, Ct);

        item.Should().NotBeNull();

        return item!.ObjectId.Value;
    }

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
