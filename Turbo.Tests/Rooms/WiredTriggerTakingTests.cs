using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Game;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Wired.Link;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Rooms.Wired.Variables.User;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Which trigger of a stack takes an event, and whom it names: a trigger that turns the event down
/// leaves it to the next one, a Link trigger on a selector hears the Links it picked, the user an
/// event is about is known before the selectors run, and a leaver is not acted on.
/// </summary>
public sealed class WiredTriggerTakingTests
{
    private const int USER = 5;
    private const int NEIGHBOUR = 6;
    private const int LINK = 30;
    private const int OTHER_LINK = 31;
    private const int TAG = 20;
    private const int WATCHED = 21;

    private readonly WiredRoom _room = new(10, 10);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();
    private RoomWiredMonitorSystem Monitor => _room.Harness.Module<RoomWiredMonitorSystem>();

    public WiredTriggerTakingTests()
    {
        _room.Enter(USER, 4, 4);
        _room.Enter(NEIGHBOUR, 5, 4);
    }

    [Fact]
    public async Task A_keyword_only_the_owner_may_say_leaves_the_line_to_the_next_trigger()
    {
        await AddKeywordAsync(1, ownerOnly: true);
        await AddKeywordAsync(2, ownerOnly: false);
        await AddKeywordAsync(4, ownerOnly: true);
        await AddLogAsync(3);
        await BuildAsync(0, 0);

        await PublishAsync(Say(100 + USER));
        Logged().Should().Be(1);

        await PublishAsync(Say(_room.Harness.State.RoomSnapshot.OwnerId));
        Logged().Should().Be(2, "one line runs the stack once, whichever trigger takes it");
    }

    [Fact]
    public async Task An_event_several_triggers_turn_down_is_one_visit_paid_for_once()
    {
        // Room for one run of the stack and its effect, not for two runs of the stack.
        _room.Harness.Room.UseWiredConfig(
            new WiredConfig
            {
                ExecutionCostPerStack = 1,
                ExecutionCostPerAction = 0.1,
                ExecutionCostPerTarget = 0,
                ExecutionCostCap = 1.5,
            }
        );
        await AddKeywordAsync(1, ownerOnly: true);
        await AddKeywordAsync(2, ownerOnly: false);
        await AddKeywordAsync(4, ownerOnly: true);
        await AddLogAsync(3);
        await BuildAsync(0, 0);

        await PublishAsync(Say(100 + USER));

        Logged().Should().Be(1);
    }

    [Theory]
    [InlineData(LINK, 1)]
    [InlineData(OTHER_LINK, 0)]
    public async Task A_link_trigger_on_a_selector_hears_only_the_links_it_picked(
        int link,
        int fired
    )
    {
        AddLink(LINK, 9, 9);
        AddLink(OTHER_LINK, 9, 8);
        _room.AddBox<WiredTriggerReceiveMessage>(1, 0, 0, "wf_trg_receive_message");
        await SavedAsync<UpdateTriggerMessage>(
            1,
            furniSources:
            [
                [WiredFurniSourceType.SelectorItems],
            ]
        );
        _room.AddBox<WiredSelectorSelectedItems>(2, 0, 0, "wf_slc_furni_picks");
        await SavedAsync<UpdateSelectorMessage>(
            2,
            stuffIds: [LINK],
            definitionSpecifics: [false, false]
        );
        await AddLogAsync(3);
        await BuildAsync(0, 0);

        await PublishAsync(
            new WiredLinkReceivedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                LinkIds = [link],
                Payload = new WiredLinkPayload { SourceRoomId = 2, Message = "hi" },
            }
        );

        Logged().Should().Be(fired);
    }

    [Fact]
    public async Task Selectors_find_who_is_beside_the_user_a_variable_changed_on()
    {
        var watched = await AddUserVariableAsync(WATCHED, 8, 8, "watched");
        var tag = await AddUserVariableAsync(TAG, 8, 7, "tag");

        _room.AddBox<WiredTriggerVariableChanged>(1, 0, 0, "wf_trg_var_changed");
        await SavedAsync<UpdateTriggerMessage>(
            1,
            [1, 1, 0, 0, -1],
            variableIds: [watched.GetVarSnapshot().VariableId.ToString()]
        );
        await TagNeighboursAsync(tag);

        (await watched.GiveValueAsync(Key(watched, USER), 1)).Should().BeTrue();
        await TickAsync(2);

        tag.TryGetValue(Key(tag, NEIGHBOUR), out _).Should().BeTrue();
    }

    [Fact]
    public async Task Selectors_find_who_is_beside_the_scorer()
    {
        var tag = await AddUserVariableAsync(TAG, 8, 7, "tag");

        _room.AddBox<WiredTriggerScoreAchieved>(1, 0, 0, "wf_trg_score_achieved");
        await SavedAsync<UpdateTriggerMessage>(1, [5, 0]);
        await TagNeighboursAsync(tag);

        await PublishAsync(
            new GameScoreChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                Team = GameTeamType.Red,
                PreviousScore = 0,
                Score = 5,
                ScoredBy = USER,
            }
        );

        tag.TryGetValue(Key(tag, NEIGHBOUR), out _).Should().BeTrue();
    }

    [Fact]
    public async Task Writing_a_leavers_position_puts_nobody_on_a_tile()
    {
        var x = new UserPositionXVariable(_room.Harness.Room);
        Wired.VariablesById()[x.GetVarSnapshot().VariableId] = x;

        _room.AddBox<WiredTriggerHabboLeaveRoom>(1, 0, 0, "wf_trg_leave_room");
        await SavedAsync<UpdateTriggerMessage>(1);
        _room.AddBox<WiredActionChangeVariable>(2, 0, 0, "wf_act_change_var_val");
        await SavedAsync<UpdateActionMessage>(
            2,
            [
                (int)WiredVariableTargetType.User,
                (int)WiredVariableOperationType.Set,
                0,
                0,
                7,
                (int)WiredVariableTargetType.Global,
            ],
            playerSources:
            [
                [WiredPlayerSourceType.TriggeredUser],
            ],
            definitionSpecifics: [0],
            variableIds: [x.GetVarSnapshot().VariableId.ToString()]
        );
        await AddLogAsync(3);
        await BuildAsync(0, 0);

        await _room.Harness.Room.RemoveAvatarFromPlayerAsync(
            ActionContext.CreateForSystem(1),
            (PlayerId)(100 + USER),
            Ct
        );
        await TickAsync(2);

        Logged().Should().Be(1, "the leaver's stack ran");
        _room
            .Harness.State.TileAvatarStacks.SelectMany(stack => stack)
            .Should()
            .NotContain((RoomObjectId)USER);
    }

    /// <summary>The effect of the stack at (0,0): "tag" to whoever stands around the triggering user.</summary>
    private async Task TagNeighboursAsync(WiredVariableUser tag)
    {
        _room.AddBox<WiredSelectorEntitiesInNeighborhood>(2, 0, 0, "wf_slc_users_neighborhood");
        await SavedAsync<UpdateSelectorMessage>(
            2,
            [1, 0, 0, (1 << 9) - 1],
            playerSources:
            [
                [WiredPlayerSourceType.TriggeredUser],
            ],
            definitionSpecifics: [false, false]
        );
        _room.AddBox<WiredActionGiveVariable>(3, 0, 0, "wf_act_give_var");
        await SavedAsync<UpdateActionMessage>(
            3,
            [(int)WiredVariableTargetType.User, 0, 7, 0],
            playerSources:
            [
                [WiredPlayerSourceType.SelectorUsers],
            ],
            definitionSpecifics: [0],
            variableIds: [tag.GetVarSnapshot().VariableId.ToString()]
        );
        await BuildAsync(0, 0);
    }

    private async Task AddKeywordAsync(int id, bool ownerOnly)
    {
        _room.AddBox<WiredTriggerHabboSaysKeyword>(id, 0, 0, "wf_trg_says_something");
        await SavedAsync<UpdateTriggerMessage>(id, [ownerOnly ? 1 : 0, 0, 0], text: "go");
    }

    private async Task AddLogAsync(int id)
    {
        _room.AddBox<WiredActionWriteToLogs>(id, 0, 0, "wf_act_log");
        await SavedAsync<UpdateActionMessage>(
            id,
            [(int)WiredLogLevelType.Warning],
            text: "fired",
            definitionSpecifics: [0]
        );
    }

    private void AddLink(int id, int x, int y) =>
        _room.AddFloorItem(
            id,
            x,
            y,
            FurnitureWiredLinkLogic.CLASSNAME,
            canWalk: false,
            createLogic: (factory, ctx) => new FurnitureWiredLinkLogic(factory, ctx)
        );

    private async Task<WiredVariableUser> AddUserVariableAsync(int id, int x, int y, string name)
    {
        var variable = _room.AddBox<WiredVariableUser>(id, x, y, "wf_var_user");

        await SavedAsync<UpdateVariableMessage>(
            id,
            [(int)WiredAvailabilityType.UserActive, 1],
            text: name
        );
        await variable.LoadWiredAsync(Ct);
        await BuildAsync(x, y);

        return variable;
    }

    private static WiredVariableKey Key(WiredVariableUser variable, int user) =>
        new(variable.GetVarSnapshot().VariableId, WiredVariableTargetType.User, user);

    private PlayerChatEvent Say(PlayerId playerId) =>
        new()
        {
            RoomId = 1,
            CausedBy = ActionContext.CreateForPlayer(playerId, (RoomId)1),
            PlayerId = playerId,
            ObjectId = USER,
            ChatType = RoomChatType.Chat,
            StyleId = 0,
            TrackingId = -1,
            Gesture = AvatarGestureType.None,
            Text = "go",
        };

    private int Logged() => Monitor.GetRoomLogPage(1, 100, -1, -1, "fired").TotalEntries;

    private async Task SavedAsync<TMessage>(
        int id,
        int[]? intParams = null,
        int[]? stuffIds = null,
        WiredFurniSourceType[][]? furniSources = null,
        WiredPlayerSourceType[][]? playerSources = null,
        object[]? definitionSpecifics = null,
        string text = "",
        string[]? variableIds = null
    )
        where TMessage : UpdateWiredMessage =>
        (
            await _room.SaveAsync<TMessage>(
                id,
                intParams,
                stuffIds,
                furniSources: furniSources,
                playerSources: playerSources,
                definitionSpecifics: definitionSpecifics,
                stringParam: text,
                variableIds: variableIds
            )
        )
            .Should()
            .BeTrue();

    private async Task PublishAsync(RoomEvent evt)
    {
        await _room.Harness.Room.PublishRoomEventAsync(evt, Ct);
        await TickAsync(2);
    }

    private async Task BuildAsync(int x, int y)
    {
        await Wired.OnRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [_room.Map.ToIdx(x, y)],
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
