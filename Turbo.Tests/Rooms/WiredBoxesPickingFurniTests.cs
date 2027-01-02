using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The wired menu's inspection tab lights up the boxes that use the inspected furni (Flash
/// <c>WiredMenuInspectionTab.onHighlightWiredsClicked</c>) from the last list of
/// <c>WiredVariablesForObject</c>. Ours was always empty, so the button never enabled.
/// </summary>
public sealed class WiredBoxesPickingFurniTests
{
    private const int TOGGLE = 1;
    private const int SIGNAL = 2;
    private const int OTHER = 3;
    private const int ANTENNA = 10;
    private const int LAMP = 11;
    private const int CHAIR = 12;
    private const int POSTER = 13;

    private static readonly ActionContext _system = ActionContext.CreateForSystem(1);

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public WiredBoxesPickingFurniTests()
    {
        _room.AddFloorItem(ANTENNA, 2, 2, "wf_antenna1");
        _room.AddFloorItem(LAMP, 3, 2);
        _room.AddFloorItem(CHAIR, 4, 2);
        _room.AddWallItem(POSTER);
        _room.AddBox<WiredActionToggleItemState>(TOGGLE, 0, 0, "wf_act_toggle_state");
        _room.AddBox<WiredActionSendSignal>(SIGNAL, 1, 0, "wf_act_send_signal");
        _room.AddBox<WiredActionToggleItemState>(OTHER, 2, 0, "wf_act_toggle_state");
    }

    [Fact]
    public async Task A_furni_names_every_box_that_picked_it_in_either_slot()
    {
        (await SaveToggleAsync(TOGGLE, LAMP)).Should().BeTrue();
        // The lamp in the second slot: the furni this box forwards.
        (
            await _room.SaveAsync<UpdateActionMessage>(
                SIGNAL,
                intParams: [0, 0],
                stuffIds: [ANTENNA],
                stuffIds2: [LAMP],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                    [WiredFurniSourceType.SecondaryItems],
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
        (await SaveToggleAsync(OTHER, ANTENNA)).Should().BeTrue();

        (await BoxesUsingAsync(LAMP)).Should().BeEquivalentTo([TOGGLE, SIGNAL]);
        (await BoxesUsingAsync(ANTENNA)).Should().BeEquivalentTo([SIGNAL, OTHER]);
        (await BoxesUsingAsync(CHAIR)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_wall_item_names_its_boxes_too()
    {
        (await SaveToggleAsync(TOGGLE, -POSTER)).Should().BeTrue();

        (await BoxesUsingAsync(POSTER)).Should().Equal(TOGGLE);
    }

    [Fact]
    public async Task A_box_saved_without_the_furni_is_no_longer_named()
    {
        (await SaveToggleAsync(TOGGLE, LAMP)).Should().BeTrue();
        (await SaveToggleAsync(TOGGLE, CHAIR)).Should().BeTrue();

        (await BoxesUsingAsync(LAMP)).Should().BeEmpty();
        (await BoxesUsingAsync(CHAIR)).Should().Equal(TOGGLE);
    }

    [Fact]
    public async Task A_user_with_the_id_of_a_picked_furni_names_no_box()
    {
        _room.Enter(LAMP, 5, 5);
        (await SaveToggleAsync(TOGGLE, LAMP)).Should().BeTrue();

        var variables = await _room.Harness.Room.GetAllVariablesForBindingAsync(
            _system,
            new WiredVariableBinding(WiredVariableTargetType.User, LAMP),
            Ct
        );

        variables!.TargetPresent.Should().BeTrue();
        variables.ConfiguredInWireds.Should().BeEmpty();
    }

    [Fact]
    public async Task The_answer_to_a_poll_ends_with_the_boxes()
    {
        var harness = new PacketHarness();

        harness.Fakes.Handlers["GetAllVariablesForBindingAsync"] = _ =>
            Task.FromResult<WiredObjectVariablesSnapshot?>(
                new WiredObjectVariablesSnapshot
                {
                    TargetPresent = true,
                    Values = [],
                    ConfiguredInWireds = [TOGGLE, SIGNAL],
                }
            );

        var replies = await harness.SendAsync(
            PacketHarness.Incoming("WiredGetVariablesForObjectMessageEvent"),
            PacketHarness.Payload(w => w.Int((int)WiredVariableTargetType.Furni).Int(LAMP)),
            playerId: 1,
            roomId: 1
        );

        var reply = replies.Should().ContainSingle().Subject;

        reply.PopInt().Should().Be((int)WiredVariableTargetType.Furni);
        reply.PopInt().Should().Be(LAMP);
        reply.PopInt().Should().Be(0);
        reply.PopInt().Should().Be(2);
        reply.PopInt().Should().Be(TOGGLE);
        reply.PopInt().Should().Be(SIGNAL);
        reply.Remaining.Should().Be(0);
    }

    private Task<bool> SaveToggleAsync(int boxId, int pick) =>
        _room.SaveAsync<UpdateActionMessage>(
            boxId,
            intParams: [0],
            stuffIds: [pick],
            furniSources:
            [
                [WiredFurniSourceType.SelectedItems],
            ],
            definitionSpecifics: [0]
        );

    private async Task<List<int>> BoxesUsingAsync(int furniId) =>
        (
            await _room.Harness.Room.GetAllVariablesForBindingAsync(
                _system,
                new WiredVariableBinding(WiredVariableTargetType.Furni, furniId),
                Ct
            )
        )!.ConfiguredInWireds;
}
