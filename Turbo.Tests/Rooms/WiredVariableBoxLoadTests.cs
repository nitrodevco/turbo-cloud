using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A room describing its variable boxes from what their rows hold, all in one pass as when it
/// loads: one box that cannot load does not take the others with it, and the order the furni
/// came in does not decide whether an echo works.
/// </summary>
public sealed class WiredVariableBoxLoadTests
{
    private const int FIRST = 10;
    private const int SECOND = 11;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_box_that_fails_to_load_leaves_the_boxes_after_it_working()
    {
        _room.Harness.Fakes.Handlers[nameof(IRoomGrain.SubscribeSharedWiredVariableAsync)] = _ =>
            throw new InvalidOperationException("the room is gone");
        _room.AddBox<WiredVariableReference>(FIRST, 3, 3, "wf_var_reference");
        _room
            .FloorItem(FIRST)
            .SetExtraData(
                """
                {"wired":{"IntParams":[0],"StringParam":"linked","VariableIds":["123456"]},
                "variable_reference":{"RoomId":99,"VariableId":"123456","TargetType":2,"Flags":1}}
                """
            );
        AddGlobal(_room, SECOND, availability: 1);

        await LoadBoxesAsync(_room, FIRST, SECOND);

        Names(_room).Should().Equal("coins");
    }

    [Fact]
    public async Task An_echo_loaded_before_its_source_reads_it()
    {
        // The id of the variable that box makes, from a room of its own.
        var elsewhere = new WiredRoom(8, 8);
        var sourceId = AddGlobal(elsewhere, SECOND, availability: 1);
        await LoadBoxesAsync(elsewhere, SECOND);

        var echo = _room.AddBox<WiredVariableEcho>(FIRST, 3, 3, "wf_var_echo");
        _room
            .FloorItem(FIRST)
            .SetExtraData(
                $$$"""{"wired":{"StringParam":"mirror","VariableIds":["{{{sourceId.GetVarSnapshot().VariableId}}}"]}}"""
            );
        var source = AddGlobal(_room, SECOND, availability: 1);

        await LoadBoxesAsync(_room, FIRST, SECOND);
        (
            await source.SetValueAsync(
                _room.Harness.Fakes.Create<IWiredExecutionContext>(),
                Global(source),
                7
            )
        )
            .Should()
            .BeTrue();

        echo.GetVarSnapshot().TargetType.Should().Be(WiredVariableTargetType.Global);
        echo.TryGetValue(Global(echo), out var value).Should().BeTrue();
        ((long)value).Should().Be(7);
    }

    [Fact]
    public async Task A_stored_availability_the_box_does_not_offer_starts_over_and_can_be_saved_again()
    {
        AddGlobal(_room, FIRST, availability: 5);

        await LoadBoxesAsync(_room, FIRST);

        Names(_room).Should().Equal("coins");
        (
            await _room.SaveAsync<UpdateVariableMessage>(
                FIRST,
                intParams: [(int)WiredAvailabilityType.Persistent],
                stringParam: "gems"
            )
        )
            .Should()
            .BeTrue();
        _room.FloorItem(FIRST).ExtraData.GetJsonString().Should().Contain("gems");
    }

    private static WiredVariableRoom AddGlobal(WiredRoom room, int id, int availability)
    {
        var box = room.AddBox<WiredVariableRoom>(id, 5, 5, "wf_var_room");

        room.FloorItem(id)
            .SetExtraData(
                $$$"""{"wired":{"IntParams":[{{{availability}}}],"StringParam":"coins"}}"""
            );

        return box;
    }

    private static WiredVariableKey Global(FurnitureWiredVariableLogic variable) =>
        new(variable.GetVarSnapshot().VariableId, WiredVariableTargetType.Global, 0);

    private static IEnumerable<string> Names(WiredRoom room) =>
        room
            .Harness.Room.WiredSystem.GetAllVariables()
            .Select(x => x.GetVarSnapshot().VariableName);

    private static async Task LoadBoxesAsync(WiredRoom room, params int[] boxIds)
    {
        var wired = room.Harness.Module<RoomWiredSystem>();

        await wired.OnRoomEventAsync(
            new WiredVariableBoxChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                BoxIds = [.. boxIds],
            },
            Ct
        );
        await wired.ProcessWiredAsync(11_000, dormant: false, Ct);
    }
}
