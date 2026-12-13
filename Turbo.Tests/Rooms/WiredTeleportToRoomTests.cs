using System.Text.Json;
using FluentAssertions;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "WIRED Effect: Teleport to Room" leads through room linkers (<c>wf_room_linker</c>) and
/// nothing else. A furni source may bring any furni: the box takes the linkers among them and,
/// of several, one at random each time it runs. It used to follow the first furni carrying a
/// link, a teleporter included, whose pair lets users past the door of the room it stands in.
/// </summary>
public sealed class WiredTeleportToRoomTests
{
    private const int BOX = 1;
    private const int TELEPORTER = 10;
    private const int LAMP = 11;
    private const int LINKER_A = 12;
    private const int LINKER_B = 13;
    private const int TELEPORTER_ROOM = 900;
    private const int ROOM_A = 901;
    private const int ROOM_B = 902;
    private const int PLAYER_INDEX = 1;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Of_the_furni_a_selector_brings_one_room_linker_is_followed_at_random()
    {
        var teleporter = _room.AddFloorItem(
            TELEPORTER,
            2,
            2,
            TeleportFurniture.LOGIC_NAME,
            createLogic: (stuffData, ctx) => new FurnitureTeleportLogic(stuffData, ctx)
        );
        teleporter.SetExtraData(LeadingTo(TELEPORTER_ROOM));
        _room.AddFloorItem(LAMP, 3, 2);
        AddLinker(LINKER_A, 4, 2, ROOM_A);
        AddLinker(LINKER_B, 5, 2, ROOM_B);

        var player = _room.Enter(PLAYER_INDEX, 1, 1);
        var box = _room.AddBox<WiredActionTeleportToRoom>(BOX, 0, 0, "wf_act_teleport_to_room");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                BOX,
                furniSources:
                [
                    [WiredFurniSourceType.SelectorItems],
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.SelectorUsers],
                ]
            )
        )
            .Should()
            .BeTrue();

        for (var run = 0; run < 60; run++)
        {
            var ctx = new WiredExecutionContext(_room.Harness.Room)
            {
                CancellationToken = Ct,
                SelectorPool = new WiredSelectionSet(),
            };
            ctx.SelectorPool.SelectedFurniIds.UnionWith([TELEPORTER, LAMP, LINKER_A, LINKER_B]);
            ctx.SelectorPool.SelectedAvatarIds.Add(player.ObjectId);

            (await box.ExecuteAsync(ctx, Ct)).Should().BeTrue();
        }

        var rooms = _room
            .Harness.Fakes.Log.Of("ForwardToRoomAsync")
            .Select(x => x.Args.OfType<RoomId>().Single().Value)
            .ToList();

        rooms.Should().HaveCount(60);
        rooms.Distinct().Should().BeEquivalentTo([ROOM_A, ROOM_B]);
    }

    // The box's editor has no text field; a room id sent as its text used to forward the users
    // there when no furni led anywhere.
    [Fact]
    public async Task A_room_id_sent_as_text_sends_nobody()
    {
        var player = _room.Enter(PLAYER_INDEX, 1, 1);
        var box = _room.AddBox<WiredActionTeleportToRoom>(BOX, 0, 0, "wf_act_teleport_to_room");

        await _room.SaveAsync<UpdateActionMessage>(
            BOX,
            stringParam: "900",
            playerSources:
            [
                [WiredPlayerSourceType.SelectorUsers],
            ]
        );

        var ctx = new WiredExecutionContext(_room.Harness.Room)
        {
            CancellationToken = Ct,
            SelectorPool = new WiredSelectionSet(),
        };
        ctx.SelectorPool.SelectedAvatarIds.Add(player.ObjectId);

        (await box.ExecuteAsync(ctx, Ct)).Should().BeFalse();
        _room.Harness.Fakes.Log.Of("ForwardToRoomAsync").Should().BeEmpty();
    }

    private void AddLinker(int id, int x, int y, int roomId) =>
        _room
            .AddFloorItem(
                id,
                x,
                y,
                TeleportFurniture.ROOM_LINKER_CLASSNAME,
                createLogic: (stuffData, ctx) => new FurnitureRoomLinkerLogic(stuffData, ctx)
            )
            .SetExtraData(LeadingTo(roomId));

    private static string LeadingTo(int roomId) =>
        JsonSerializer.Serialize(
            new Dictionary<string, object>
            {
                [RoomLinkerData.SECTION] = new RoomLinkerData { RoomId = roomId },
            }
        );
}
