using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Context Menu Item" and "User clicks context menu" (client build 140): the room sends the
/// buttons of a menu and asks everything again when one is pressed.
/// </summary>
public sealed class WiredContextMenuTests
{
    private const int USER = 5;
    private const int OTHER = 6;
    private const int ITEM = 1;
    private const int TRIGGER = 2;

    private readonly WiredStacks _stacks = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WiredRoom Room => _stacks.Room;

    public WiredContextMenuTests()
    {
        Room.Enter(USER, 1, 1);
        Room.Enter(OTHER, 4, 4);
        Room.AddBox<WiredAddonContextMenuItem>(ITEM, 0, 0, "wf_xtra_context_menu_item");
    }

    [Fact]
    public async Task A_button_is_in_the_menu_of_whoever_it_is_for_and_its_press_fires_the_trigger()
    {
        var greeted = await _stacks.AddUserVariableAsync("greeted");
        await SaveItemAsync(Params(users: true), "greet\tSay hello");
        await AddGivingTriggerAsync(greeted, users: true);

        (await MenuOfAsync(OTHER))
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new
                {
                    OptionId = (RoomObjectId)ITEM,
                    Name = "Say hello",
                    Enabled = true,
                }
            );

        await PressAsync(OTHER);
        await _stacks.TickAsync();

        _stacks.ValueOf(greeted, USER).Should().Be(7);
    }

    [Fact]
    public async Task A_button_for_furni_is_not_in_a_users_menu_and_cannot_be_pressed_there()
    {
        var greeted = await _stacks.AddUserVariableAsync("greeted");
        await SaveItemAsync(Params(users: false), "greet\tSay hello");
        await AddGivingTriggerAsync(greeted, users: false);

        (await MenuOfAsync(OTHER)).Should().BeEmpty();
        await PressAsync(OTHER);
        await _stacks.TickAsync();

        _stacks.ValueOf(greeted, USER).Should().BeNull();
    }

    [Theory]
    [InlineData("Not An Id!\tText", "wiredfurni.error.context_menu.invalid_id")]
    [InlineData("greet\t", "wiredfurni.error.context_menu.invalid_text")]
    [InlineData("greet\tone\ttwo", "wiredfurni.error.context_menu.invalid_text")]
    public async Task A_button_without_a_name_or_a_text_is_refused(string text, string error) =>
        (
            await Room.SaveWithResultAsync<UpdateAddonMessage>(
                ITEM,
                Params(users: true),
                stringParam: text
            )
        )
            .ErrorKey.Should()
            .Be(error);

    [Fact]
    public async Task Two_buttons_cannot_have_one_id()
    {
        await SaveItemAsync(Params(users: true), "greet\tSay hello");
        Room.AddBox<WiredAddonContextMenuItem>(3, 2, 0, "wf_xtra_context_menu_item");

        (
            await Room.SaveWithResultAsync<UpdateAddonMessage>(
                3,
                Params(users: true),
                stringParam: "greet\tAgain"
            )
        )
            .ErrorKey.Should()
            .Be("wiredfurni.error.context_menu.duplicate_id");
    }

    // The type, six unused conditions, then floor, wall, users, pets, bots and which of them.
    private static int[] Params(bool users) =>
        [
            users ? 1 : 0,
            .. Enumerable.Repeat<int[]>([0, 0, 1, 2, 0, 0, -10], 6).SelectMany(x => x),
            1,
            1,
            1,
            0,
            0,
            0,
            0,
        ];

    private async Task SaveItemAsync(int[] intParams, string text)
    {
        (await Room.SaveAsync<UpdateAddonMessage>(ITEM, intParams, stringParam: text))
            .Should()
            .BeTrue();
        await _stacks.BuildAsync(0, 0);
    }

    private async Task AddGivingTriggerAsync(WiredVariableUser variable, bool users)
    {
        Room.AddBox<WiredTriggerClickContextMenu>(TRIGGER, 5, 5, "wf_trg_click_context_menu");
        (await Room.SaveAsync<UpdateTriggerMessage>(TRIGGER, [users ? 1 : 0], stringParam: "greet"))
            .Should()
            .BeTrue();
        await _stacks.AddActionAsync<WiredActionGiveVariable>(
            5,
            5,
            "wf_act_give_var",
            [(int)WiredVariableTargetType.User, 0, 7, 0],
            variableIds: [variable.GetVarSnapshot().VariableId.ToString()]
        );
    }

    private async Task<IReadOnlyList<WiredContextMenuOptionSnapshot>> MenuOfAsync(int objectId)
    {
        await Room.Harness.Room.WiredClickAvatarAsync(Room.ContextFor(USER), objectId, Ct);

        return
        [
            .. Room
                .Harness.Fakes.SentToPlayer<WiredClickUserResponseMessageComposer>(100 + USER)
                .Last()
                .Options,
        ];
    }

    private Task PressAsync(int objectId) =>
        Room.Harness.Room.SelectWiredContextMenuAsync(
            Room.ContextFor(USER),
            isUser: true,
            objectId,
            ITEM,
            Ct
        );
}
