using FluentAssertions;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;
using Turbo.Rooms.Wired.Variables;
using Turbo.Rooms.Wired.Variables.Furniture.Smart;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Smart variables (<c>~name</c>, Wired Faculty: the list released on 12/12/2024): a kind of furni
/// brings them, and the variable list has them only while one is in the room. A room linker (a
/// teleport) leads to item 77 through <c>~teleport.target_id</c>, which relinks it when written; a
/// counter clock's <c>~clock.pulse_count</c> is its time in half seconds.
/// </summary>
public sealed class WiredSmartVariableTests
{
    private const int LINKER = 30;
    private const int OTHER_LINKER = 88;
    private const int CLOCK = 31;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_smart_variable_is_listed_invisible_until_its_furni_is_in_the_room()
    {
        // hhus lists every smart variable, invisible in a room without their furni
        // (WiredAllVariablesDiffs, WIN63-202610121709: ~teleport.target_id as "~103", invisible,
        // in a room with no linker; ~clock.* visible beside a clock).
        var variable = new FurnitureTeleportTargetVariable(_room.Harness.Room);
        var id = variable.GetVarSnapshot().VariableId;
        var byId = _room.Harness.Room.WiredSystem.VariablesById();

        byId[id] = variable;

        (await Listed()).Should().Contain(id);
        id.ToString().Should().Be("~103");
        variable.GetVarSnapshot().Flags.Has(WiredVariableFlags.IsInvisible).Should().BeTrue();

        AddLinker();

        (await Listed()).Should().Contain(id);
        variable.GetVarSnapshot().Flags.Has(WiredVariableFlags.IsInvisible).Should().BeFalse();
        variable.GetVarSnapshot().VariableType.Should().Be(WiredVariableType.Smart);
        variable.GetVarSnapshot().VariableName.Should().Be("~teleport.target_id");
    }

    [Fact]
    public async Task Teleport_target_reads_the_pair_and_relinks_when_written()
    {
        var logic = AddLinker();
        AddLinker(OTHER_LINKER, 3, 1);
        var variable = new FurnitureTeleportTargetVariable(_room.Harness.Room);
        var key = Key(variable, LINKER);

        variable.TryGetValue(key, out var value).Should().BeTrue();
        ((int)value).Should().Be(77);

        (
            await variable.SetValueAsync(
                _room.Harness.Fakes.Create<IWiredExecutionContext>(),
                key,
                OTHER_LINKER
            )
        )
            .Should()
            .BeTrue();
        logic.PartnerItemId.Should().Be(OTHER_LINKER);
    }

    // Any id was stored, and a teleporter lets its users past the door of the room its partner
    // stands in: a guessed furni id walked players into a locked room. Only what the relink
    // dialog offers is taken: another teleporter standing in this room.
    [Fact]
    public async Task Teleport_target_takes_only_another_teleporter_of_this_room()
    {
        const int CHAIR = 40;
        const int ROOM_LINKER = 41;

        var logic = AddLinker();
        _room.AddFloorItem(CHAIR, 4, 4);
        _room.AddFloorItem(ROOM_LINKER, 5, 1, createLogic: (stuffData, ctx) =>
            new FurnitureRoomLinkerLogic(stuffData, ctx)
        );
        var variable = new FurnitureTeleportTargetVariable(_room.Harness.Room);
        var key = Key(variable, LINKER);
        var execution = _room.Harness.Fakes.Create<IWiredExecutionContext>();

        (await variable.SetValueAsync(execution, key, 999))
            .Should()
            .BeFalse("no such item stands in this room");
        (await variable.SetValueAsync(execution, key, CHAIR)).Should().BeFalse("not a teleporter");
        (await variable.SetValueAsync(execution, key, LINKER)).Should().BeFalse("itself");
        (await variable.SetValueAsync(execution, key, ROOM_LINKER))
            .Should()
            .BeFalse("a room linker is not stepped out of");
        logic.PartnerItemId.Should().Be(77);
    }

    // A variable's value is 64 bits and an item id or a clock's time is 32: 2^32 + 88 was cast to
    // item 88, and 2^32 + 120 to 120 pulses.
    [Fact]
    public async Task A_value_past_an_int_is_not_cut_down_to_another_one()
    {
        const long PAST_INT = 1L << 32;

        var linker = AddLinker();
        var clock = (FurnitureCounterClockLogic)
            _room
                .AddFloorItem(CLOCK, 2, 2, "wf_upcounter", createLogic: (stuffData, ctx) =>
                    new FurnitureCounterClockLogic(stuffData, ctx)
                )
                .Logic;
        var target = new FurnitureTeleportTargetVariable(_room.Harness.Room);
        var pulses = new FurnitureClockPulseCountVariable(_room.Harness.Room);
        var execution = _room.Harness.Fakes.Create<IWiredExecutionContext>();

        (await target.SetValueAsync(execution, Key(target, LINKER), PAST_INT + 88))
            .Should()
            .BeFalse();
        linker.PartnerItemId.Should().Be(77);

        (await pulses.SetValueAsync(execution, Key(pulses, CLOCK), PAST_INT + 120))
            .Should()
            .BeTrue();
        clock.HalfSeconds.Should().Be(int.MaxValue);
    }

    [Fact]
    public async Task Clock_pulse_count_is_its_half_seconds_and_sets_it()
    {
        var clock = (FurnitureCounterClockLogic)
            _room
                .AddFloorItem(CLOCK, 2, 2, "wf_upcounter", createLogic: (stuffData, ctx) =>
                    new FurnitureCounterClockLogic(stuffData, ctx)
                )
                .Logic;
        var variable = new FurnitureClockPulseCountVariable(_room.Harness.Room);
        var key = Key(variable, CLOCK);

        (
            await variable.SetValueAsync(
                _room.Harness.Fakes.Create<IWiredExecutionContext>(),
                key,
                120
            )
        )
            .Should()
            .BeTrue();
        clock.HalfSeconds.Should().Be(120);

        variable.TryGetValue(key, out var value).Should().BeTrue();
        ((int)value).Should().Be(120);

        // Not a clock: no value.
        variable.TryGetValue(Key(variable, LINKER), out _).Should().BeFalse();
    }

    [Fact]
    public async Task Background_color_reads_and_sets_a_channel_within_0_to_255()
    {
        var toner = (FurnitureBackgroundTonerLogic)
            _room
                .AddFloorItem(32, 3, 3, "background_toner", createLogic: (stuffData, ctx) =>
                    new FurnitureBackgroundTonerLogic(stuffData, ctx)
                )
                .Logic;
        var hue = new FurnitureBackgroundColorHueVariable(_room.Harness.Room);
        var key = Key(hue, 32);
        var ctx = _room.Harness.Fakes.Create<IWiredExecutionContext>();

        (await hue.SetValueAsync(ctx, key, 200)).Should().BeTrue();
        toner.ValueAt(1).Should().Be(200);
        hue.TryGetValue(key, out var value).Should().BeTrue();
        ((int)value).Should().Be(200);

        (await hue.SetValueAsync(ctx, key, 300)).Should().BeFalse();
        toner.ValueAt(1).Should().Be(200);
    }

    [Fact]
    public async Task Area_hide_sets_its_size_and_wired_gives_and_removes_its_flags()
    {
        var hider = (FurnitureAreaHideLogic)
            _room
                .AddFloorItem(33, 4, 4, "area_hide", createLogic: (stuffData, ctx) =>
                    new FurnitureAreaHideLogic(stuffData, ctx)
                )
                .Logic;
        var ctx = _room.Harness.Fakes.Create<IWiredExecutionContext>();
        var width = new FurnitureAreaHideWidthVariable(_room.Harness.Room);
        var inverted = new FurnitureAreaHideInvertedVariable(_room.Harness.Room);

        (await width.SetValueAsync(ctx, Key(width, 33), 6)).Should().BeTrue();
        hider.ValueAt(3).Should().Be(6);

        // Habbo sends ~area_hide.inverted with no value, given and removed (hhus,
        // WIN63-202610121709): giving it turns the setting on, removing it off.
        inverted.TryGetValue(Key(inverted, 33), out _).Should().BeFalse();
        (await inverted.SetValueAsync(ctx, Key(inverted, 33), 1)).Should().BeFalse();

        (await inverted.GiveValueAsync(Key(inverted, 33), 0)).Should().BeTrue();
        hider.ValueAt(7).Should().Be(1);
        inverted.TryGetValue(Key(inverted, 33), out _).Should().BeTrue();

        inverted.RemoveValue(Key(inverted, 33)).Should().BeTrue();
        hider.ValueAt(7).Should().Be(0);
        inverted.TryGetValue(Key(inverted, 33), out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(false, 7)]
    [InlineData(true, 250)]
    public void Chest_available_amount_is_its_items_or_its_credits(bool coins, int expected)
    {
        var chest = AddChest(34, coins);
        var variable = new FurnitureChestAvailableAmountVariable(_room.Harness.Room);

        typeof(FurnitureWiredChestLogic)
            .GetProperty(nameof(FurnitureWiredChestLogic.Summary))!
            .SetValue(chest, WiredChestSummarySnapshot.Empty with { ItemCount = 7, Coins = 250 });

        variable.TryGetValue(Key(variable, 34), out var value).Should().BeTrue();
        ((int)value).Should().Be(expected);
    }

    [Fact]
    public void Chest_is_open_is_its_state_and_is_donatable_its_owners_setting()
    {
        var chest = AddChest(35, coins: false);
        var isOpen = new FurnitureChestIsOpenVariable(_room.Harness.Room);
        var isDonatable = new FurnitureChestIsDonatableVariable(_room.Harness.Room);
        var map = (IMapStuffData)chest.StuffData;

        map.Data[WiredChestData.EVERYONE_CAN_OPEN] = WiredChestData.TRUE;
        map.Data[WiredChestData.EVERYONE_CAN_DONATE] = WiredChestData.FALSE;

        isOpen.TryGetValue(Key(isOpen, 35), out _).Should().BeFalse();

        chest.StuffData.SetState("1");

        // Yes/no variables with no value (hhus, WIN63-202610121709): held while the answer is yes.
        isOpen.TryGetValue(Key(isOpen, 35), out _).Should().BeTrue();
        isDonatable.TryGetValue(Key(isDonatable, 35), out _).Should().BeFalse();
    }

    [Fact]
    public void Chest_capacity_locked_and_auto_lock_follow_its_settings()
    {
        // Habbo's ~chest.capacity (~133) has a value, ~chest.locked (~131) and
        // ~chest.is_auto_lock (~132) none (hhus, WIN63-202610121709).
        var chest = AddChest(36, coins: false);
        var capacity = new FurnitureChestCapacityVariable(_room.Harness.Room);
        var locked = new FurnitureChestLockedVariable(_room.Harness.Room);
        var autoLock = new FurnitureChestIsAutoLockVariable(_room.Harness.Room);
        var map = (IMapStuffData)chest.StuffData;

        typeof(FurnitureWiredChestLogic)
            .GetProperty(nameof(FurnitureWiredChestLogic.Summary))!
            .SetValue(chest, WiredChestSummarySnapshot.Empty with { MaxCapacity = 100 });
        map.Data[WiredChestData.CAPACITY] = "40";
        map.Data[WiredChestData.LOCKED] = WiredChestData.FALSE;
        map.Data[WiredChestData.AUTO_LOCK] = WiredChestData.TRUE;

        capacity.TryGetValue(Key(capacity, 36), out var value).Should().BeTrue();
        ((int)value).Should().Be(40);
        locked.TryGetValue(Key(locked, 36), out _).Should().BeFalse();
        autoLock.TryGetValue(Key(autoLock, 36), out _).Should().BeTrue();

        map.Data[WiredChestData.LOCKED] = WiredChestData.TRUE;

        locked.TryGetValue(Key(locked, 36), out _).Should().BeTrue();
    }

    private FurnitureWiredChestLogic AddChest(int id, bool coins) =>
        (FurnitureWiredChestLogic)
            _room
                .AddFloorItem(
                    id,
                    5,
                    5,
                    coins ? "wired_chest_coins" : "wired_chest_furni",
                    createLogic: (factory, ctx) =>
                        coins
                            ? new FurnitureWiredCoinsChestLogic(factory, ctx)
                            : new FurnitureWiredFurniChestLogic(factory, ctx)
                )
                .Logic;

    private FurnitureTeleportLogic AddLinker(int id = LINKER, int x = 1, int y = 1)
    {
        var item = _room.AddFloorItem(
            id,
            x,
            y,
            TeleportFurniture.LOGIC_NAME,
            createLogic: (stuffData, ctx) => new FurnitureTeleportLogic(stuffData, ctx)
        );

        item.SetExtraData(TeleportFurniture.PairExtraData(77));

        return (FurnitureTeleportLogic)item.Logic;
    }

    private async Task<List<WiredVariableId>> Listed() =>
        [
            .. (
                await _room.Harness.Room.WiredSystem.GetWiredVariablesSnapshotAsync(Ct)
            ).Variables.Select(x => x.VariableId),
        ];

    private static WiredVariableKey Key(WiredInternalVariable variable, int itemId) =>
        new(variable.GetVarSnapshot().VariableId, WiredVariableTargetType.Furni, itemId);
}
