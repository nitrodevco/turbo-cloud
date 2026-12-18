using FluentAssertions;
using Turbo.Database.Furniture;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Large Block (<c>bc_block_1*1</c>, height 1, five states, customparams -0.25): its asset's
/// logic is <c>furniture_multiheight</c> and each state draws it a quarter lower. Reported as
/// "lowering the block keeps its original height": the block looked lower and everything still
/// stood on it at height 1, since the server knew it only as plain furniture. The elevation
/// blocks, stages and stairs go the other way, by a positive step, and kept the height of their
/// first state.
/// </summary>
public sealed class MultiHeightBlockTests
{
    private const int BLOCK = 40;

    private readonly WiredRoom _room = new();
    private long _now = 10_000;

    [Theory]
    [InlineData(0, 100)]
    [InlineData(1, 75)]
    [InlineData(2, 50)]
    [InlineData(4, 0)]
    public async Task Each_state_lowers_the_block_and_its_tile_a_quarter(int state, int height)
    {
        var block = AddBlock();

        await block.Logic.SetStateAsync(state);

        block.Logic.Should().BeOfType<FurnitureMultiHeightLogic>();
        block.GetStackHeight().ToInt().Should().Be(height);
        _room.Map.GetTileHeight(_room.Map.ToIdx(2, 2)).ToInt().Should().Be(height);
    }

    // Stack height, states and customparams as the hotel's definitions have them; the heights are
    // those their art is drawn at (eleblock1 0, 0.5 ... 2; hs_stage_blue 0.84, 1.47, 2.09).
    [Theory]
    [InlineData("eleblock1", 0, 5, "0.5", 0, 0)]
    [InlineData("eleblock1", 0, 5, "0.5", 1, 50)]
    [InlineData("eleblock1", 0, 5, "0.5", 4, 200)]
    [InlineData("purablk_c16_eleblock*3", 0, 5, "0.5", 2, 100)]
    [InlineData("hs_stage_blue", 80, 3, "0.64", 0, 80)]
    [InlineData("hs_stage_blue", 80, 3, "0.64", 2, 208)]
    [InlineData("newbie_stairs_pink", 50, 3, "0.64,1", 1, 114)]
    [InlineData("snowb_slope", 0, 8, "1.2,97,97,0,0,4", 3, 360)]
    [InlineData("jungle_c16_treestage", 95, 5, "2", 4, 895)]
    public async Task Each_state_raises_a_stage_or_an_elevation_block_by_its_step(
        string name,
        int stackHeight,
        int states,
        string customParams,
        int state,
        int height
    )
    {
        var stage = AddFurni(BLOCK, name, stackHeight, states, customParams);

        await stage.Logic.SetStateAsync(state);

        stage.Logic.Should().BeOfType<FurnitureMultiHeightLogic>();
        HeightOf(stage.GetStackHeight()).Should().Be(height);
        HeightOf(_room.Map.GetTileHeight(_room.Map.ToIdx(2, 2))).Should().Be(height);

        if (state > 0)
            _room
                .Harness.Fakes.SentToRoom<ObjectUpdateMessageComposer>()
                .Should()
                .Contain(x =>
                    x.FloorItem.ObjectId == BLOCK && HeightOf(x.FloorItem.StackHeight) == height
                );
    }

    // A positive number is something else on other furni: the milk bowl's 1, a trap's effect and
    // time, a team gate's team and effect.
    [Theory]
    [InlineData("milkbowl", 6, "1")]
    [InlineData("pirate_sandtrap", 2, "163,3000")]
    [InlineData("bb_gate_r", 6, "1,33")]
    public async Task A_furni_whose_custom_params_are_no_step_keeps_its_height(
        string name,
        int states,
        string customParams
    )
    {
        var furni = AddFurni(BLOCK, name, 10, states, customParams);

        await furni.Logic.SetStateAsync(1);

        furni.Logic.Should().NotBeOfType<FurnitureMultiHeightLogic>();
        HeightOf(furni.GetStackHeight()).Should().Be(10);
    }

    [Fact]
    public async Task The_room_is_sent_the_blocks_new_height()
    {
        var block = AddBlock();

        await block.Logic.SetStateAsync(2);

        _room
            .Harness.Fakes.SentToRoom<ObjectUpdateMessageComposer>()
            .Should()
            .Contain(x => x.FloorItem.ObjectId == BLOCK && x.FloorItem.StackHeight.ToInt() == 50);
    }

    // W2 action.0.X2: Toggle Furni State on a height block a user stands on. The user follows
    // the block's new top on the next user tick, 2.65 -> 2.4 -> 2.15 -> 1.9 -> 1.65 -> 2.65
    // (official client capture 2026-10-24T08-07-58, 5/5).
    [Fact]
    public async Task A_user_on_a_block_toggled_by_wired_follows_its_new_top()
    {
        var ct = TestContext.Current.CancellationToken;
        var block = AddBlock();
        var user = _room.Enter(5, 2, 2);
        var toggle = _room.AddBox<WiredActionToggleItemState>(7, 0, 0, "wf_act_toggle_state");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                7,
                intParams: [0],
                stuffIds: [BLOCK],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        _room.Map.UpdateHeightForAvatar(user);
        user.Z.ToInt().Should().Be(100);

        foreach (var height in new[] { 75, 50, 25, 0, 100 })
        {
            await toggle.ExecuteAsync(
                new WiredExecutionContext(_room.Harness.Room) { CancellationToken = ct },
                ct
            );

            user.NeedsInvoke.Should().BeTrue("the next user tick puts the user on the new top");

            await _room.Map.InvokeAvatarAsync(user, ct);

            user.Z.ToInt().Should().Be(height);
        }
    }

    // W2 action.0.B4: block K at its lowest state (0 high) with block K2 put on it at the same
    // altitude; Toggle Furni State picking both leaves K as it is and toggles K2, and toggles K
    // again once K2 is picked up (official client capture 2026-10-24, WIN63-202610201032: K 0/5,
    // K2 2/2, K after the pickup 2/2). Ours toggled K under K2.
    [Fact]
    public async Task Action0B4_ABlockWithAnotherOnTopIsNotToggledAndTheTopOneIs()
    {
        const int TOP = 41;
        var ct = TestContext.Current.CancellationToken;
        var block = AddBlock();

        await block.Logic.SetStateAsync(4);

        var top = AddBlock(TOP);
        var toggle = _room.AddBox<WiredActionToggleItemState>(7, 0, 0, "wf_act_toggle_state");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                7,
                intParams: [0],
                stuffIds: [BLOCK, TOP],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        async Task<List<RoomObjectId>> ToggleAsync()
        {
            var ctx = new WiredExecutionContext(_room.Harness.Room) { CancellationToken = ct };

            await toggle.ExecuteAsync(ctx, ct);

            return [.. ctx.FloorItemStateUpdates.Select(x => x.Item1)];
        }

        (await ToggleAsync()).Should().Equal((RoomObjectId)TOP);
        block.Logic.GetState().Should().Be(4);
        top.Logic.GetState().Should().Be(1);

        _room.Map.RemoveItem(top);
        _room.Harness.State.ItemsById.Remove(TOP);

        (await ToggleAsync()).Should().Equal((RoomObjectId)BLOCK);
        block.Logic.GetState().Should().Be(0);
    }

    // W2 trigger.4.B4 / action.0.B4c: a hand use of block K at its lowest state with block K2 on
    // it got no reply and K kept its state (2/2); K2 toggled (official client capture 2026-10-24
    // 22-26-27). Furni Is Used picking K did not fire for those uses, and fired for the uses of
    // K uncovered (2026-10-25T01-03, 0/2 and 2/2). Ours stepped K under K2, then fired the
    // trigger for the use it refused.
    [Fact]
    public async Task A_block_with_another_on_top_is_not_changed_by_hand_trigger_4_B4()
    {
        const int TOP = 41;
        const int LAMP = 42;
        var ct = TestContext.Current.CancellationToken;
        var block = AddBlock();
        var lamp = _room.AddFloorItem(LAMP, 6, 6);

        await FurniIsUsedTogglesAsync(BLOCK, LAMP);
        await block.Logic.SetStateAsync(4);

        var top = AddBlock(TOP);

        for (var use = 0; use < 2; use++)
        {
            await UseAndRunWiredAsync(BLOCK);

            lamp.Logic.GetState().Should().Be(0, "Furni Is Used does not fire for a refused use");
        }

        block.Logic.GetState().Should().Be(4);

        await UseAndRunWiredAsync(TOP);

        top.Logic.GetState().Should().Be(1);

        _room.Map.RemoveItem(top);
        _room.Harness.State.ItemsById.Remove(TOP);
        await UseAndRunWiredAsync(BLOCK);

        lamp.Logic.GetState().Should().Be(1, "the uncovered block's use fires it");

        async Task UseAndRunWiredAsync(int itemId)
        {
            await _room.Harness.Room.UseItemByIdAsync(
                ActionContext.CreateForSystem(1),
                itemId,
                param: -1,
                ct
            );
            await RunWiredAsync();
        }
    }

    private async Task FurniIsUsedTogglesAsync(int used, int toggled)
    {
        const int TRIGGER = 50;
        const int EFFECT = 51;
        var ct = TestContext.Current.CancellationToken;

        _room.AddBox<WiredTriggerHabboChangesItemState>(TRIGGER, 0, 0, "wf_trg_state_changed");
        _room.AddBox<WiredActionToggleItemState>(EFFECT, 0, 0, "wf_act_toggle_state");
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                TRIGGER,
                stuffIds: [used],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();
        (
            await _room.SaveAsync<UpdateActionMessage>(
                EFFECT,
                intParams: [0],
                stuffIds: [toggled],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();
        await _room
            .Harness.Module<RoomWiredSystem>()
            .OnRoomEventAsync(
                new RoomWiredStackChangedEvent
                {
                    RoomId = 1,
                    CausedBy = ActionContext.CreateForSystem(1),
                    StackIds = [_room.Map.ToIdx(0, 0)],
                },
                ct
            );
        await RunWiredAsync();
    }

    private async Task RunWiredAsync()
    {
        var wired = _room.Harness.Module<RoomWiredSystem>();

        for (var i = 0; i < 10; i++)
        {
            _now += 50;
            await wired.ProcessWiredAsync(
                _now,
                dormant: false,
                TestContext.Current.CancellationToken
            );
        }
    }

    /// <summary>The height in hundredths, rounded: <c>Altitude.ToInt</c> cuts 8.95 to 894.</summary>
    private static int HeightOf(Altitude height) => (int)Math.Round(height.Value * 100);

    private IRoomFloorItem AddBlock(int id = BLOCK) =>
        AddFurni(id, "bc_block_1*1", 100, 5, "-0.25");

    /// <summary>
    /// A furni at (2, 2) on the logic the furni library gives Habbo's definition of it
    /// (<see cref="StockFurnitureLogics"/>), plain furniture where it knows none.
    /// </summary>
    private IRoomFloorItem AddFurni(
        int id,
        string name,
        int stackHeight,
        int states,
        string customParams
    )
    {
        var item = _room.AddFloorItem(id, 2, 2, name);
        var logic = StockFurnitureLogics.LogicOf(
            name,
            FurnitureCategory.Default,
            states,
            customParams
        ) ?? DefaultFurnitureLogic.FLOOR;

        item.UseDefinition(
            item.Definition with
            {
                Name = name,
                LogicName = logic,
                TotalStates = states,
                StackHeight = Altitude.FromInt(stackHeight),
                CustomParams = customParams,
            }
        );
        item.SetLogic(
            _room.Harness.LogicProvider.CreateLogicInstance(
                logic,
                new RoomFloorItemContext(_room.Harness.Room, item)
            )
        );

        return item;
    }
}
