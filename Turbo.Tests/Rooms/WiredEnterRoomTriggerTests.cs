using System.Text.Json;
using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// User Enters Room as Habbo has it: its editor has no inputs (habbo-js triggerconfs
/// <c>AvatarEntersRoom</c>), so the box keeps no text and fires for whoever comes in, whether a
/// name was sent to it or came with it from a Morningstar room.
/// </summary>
public sealed class WiredEnterRoomTriggerTests
{
    private const int TARGET = 20;

    private readonly WiredRoom _room = new(8, 8);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    public WiredEnterRoomTriggerTests()
    {
        _room.AddFloorItem(TARGET, 5, 5);
        _room.Enter(5, 1, 1, name: "alice");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_name_is_not_kept_and_anyone_who_enters_sets_it_off(bool stored)
    {
        var trigger = _room.AddBox<WiredTriggerHabboJoinRoom>(1, 0, 0, "wf_trg_enter_room");

        if (stored)
        {
            _room
                .FloorItem(1)
                .ExtraData.UpdateSection(
                    ExtraDataSectionType.WIRED,
                    JsonSerializer.SerializeToNode(new WiredData { StringParam = "bob" })!
                );
            await trigger.LoadWiredAsync(Ct);
        }
        else
        {
            (await _room.SaveAsync<UpdateTriggerMessage>(1, stringParam: "bob")).Should().BeTrue();
        }

        await BuildTeleportAsync();
        await EnteredAsync(105);

        trigger.GetSnapshot().StringParam.Should().BeEmpty();
        _room.Positions().Should().Equal("5@5,5");
    }

    /// <summary>A teleport of the triggering user onto the target, under the trigger on 0,0.</summary>
    private async Task BuildTeleportAsync()
    {
        _room.AddBox<WiredActionTeleportTo>(2, 0, 0, "wf_act_teleport_to");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                2,
                intParams: [1],
                stuffIds: [TARGET],
                furniSources:
                [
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
            .BeTrue();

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

    private async Task EnteredAsync(int playerId)
    {
        await Wired.OnRoomEventAsync(
            new PlayerEnterEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForPlayer((PlayerId)playerId, (RoomId)1),
                PlayerId = playerId,
            },
            Ct
        );
        await TickAsync(3);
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
