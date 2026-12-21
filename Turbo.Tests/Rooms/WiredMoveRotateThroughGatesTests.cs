using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A 2x1 sofa in a lane of closed gates, turned and stepped south by one stack of six Move and
/// Rotate effects (stacking order: turn, step, turn, step, step, turn), as the user's room
/// "wireddd" holds it on Habbo (official client capture 2026-12-20, WIN63-202612181410, 238
/// firings from the sofa at 6,20 facing 4). Lying across the lane (facing 0 or 4) the sofa covers
/// x 6 and 7, and a gate stands at x 7 on every odd row, so a step while it lies across is always
/// blocked and a turn across it is blocked on an odd row; along the lane (2 or 6) nothing stops
/// it. The effects run in a random order, so a firing ends in one of eight places, as often as a
/// uniform draw of the order predicts (6,20 r2 49 times, 6,21 r2 43, 6,21 r6 11, 6,22 r0 23,
/// 6,22 r2 46, 6,22 r6 6, 6,23 r2 29, 6,23 r6 31; chi-square 6.4 on 7 degrees of freedom). The
/// room is told once, in one WiredMovements from 6,20 to where the sofa ended, facing the way it
/// ended, or with a plain ObjectUpdate when it only turned.
/// </summary>
public sealed class WiredMoveRotateThroughGatesTests
{
    private const int CLICK_ME = 2;
    private const int SOFA = 3;
    private const int FIRST_GATE = 100;
    private const int FIRST_EFFECT = 10;

    private const int STEP_SOUTH = 6;
    private const int TURN_CLOCKWISE = 1;

    private static readonly (int X, int Y)[] Gates =
    [
        (6, 19),
        (7, 19),
        (5, 20),
        (5, 21),
        (5, 22),
        (5, 23),
        (5, 24),
        (5, 25),
        (5, 26),
        (8, 20),
        (8, 21),
        (8, 22),
        (8, 23),
        (8, 24),
        (8, 25),
        (8, 26),
        (7, 21),
        (7, 23),
        (7, 25),
    ];

    private readonly WiredRoom _room = new(17, 28);
    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    [Fact]
    public async Task The_sofa_ends_where_a_random_order_of_the_effects_leaves_it()
    {
        await BuildAsync();

        var endedAt = new HashSet<string>();

        for (var firing = 0; firing < 200; firing++)
        {
            var (moves, updates) = await FireAsync();
            var sofa = _room.FloorItem(SOFA);
            var ended = $"{sofa.X},{sofa.Y} r{(int)sofa.Rotation}";

            endedAt.Add(ended);

            if (sofa.Y == 20)
            {
                moves.Should().BeEmpty($"firing {firing + 1} only turned the sofa");
                updates.Should().Be(1);
            }
            else
            {
                moves
                    .Should()
                    .Equal([$"3: 6,20 -> {ended}"], $"firing {firing + 1} moved the sofa once");
                updates.Should().Be(0);
            }
        }

        endedAt
            .Should()
            .BeEquivalentTo(
                "6,20 r2",
                "6,21 r2",
                "6,21 r6",
                "6,22 r0",
                "6,22 r2",
                "6,22 r6",
                "6,23 r2",
                "6,23 r6"
            );
    }

    /// <summary>
    /// Puts the sofa back at 6,20 facing 4, clicks, and returns the furni moves the room was sent
    /// and how many plain updates of the sofa.
    /// </summary>
    private async Task<(List<string> Moves, int Updates)> FireAsync()
    {
        _room.Map.MoveFloorItem(
            _room.FloorItem(SOFA),
            _room.Map.ToIdx(6, 20),
            Altitude.Zero,
            Rotation.South
        );

        var movesBefore = _room.Harness.Fakes.SentToRoom<WiredMovementsMessageComposer>().Count();
        var updatesBefore = SofaUpdates();

        await _room
            .FloorItem(CLICK_ME)
            .Logic.OnClickAsync(ActionContext.CreateForPlayer((PlayerId)105, (RoomId)1), 0, Ct);
        await TickAsync(3);

        List<string> moves =
        [
            .. _room
                .Harness.Fakes.SentToRoom<WiredMovementsMessageComposer>()
                .Skip(movesBefore)
                .SelectMany(p => p.FloorItems)
                .Select(m =>
                    $"{(int)m.ObjectId}: {m.SourceX},{m.SourceY} -> {m.TargetX},{m.TargetY} r{(int)m.Rotation}"
                ),
        ];

        return (moves, SofaUpdates() - updatesBefore);
    }

    private int SofaUpdates() =>
        _room
            .Harness.Fakes.SentToRoom<ObjectUpdateMessageComposer>()
            .Count(x => x.FloorItem.ObjectId == SOFA);

    private async Task BuildAsync()
    {
        _room.AddFloorItem(CLICK_ME, 16, 0);
        _room.AddFloorItem(
            SOFA,
            6,
            20,
            canWalk: false,
            canSit: true,
            canStack: false,
            width: 2,
            length: 1
        );

        for (var i = 0; i < Gates.Length; i++)
        {
            var (x, y) = Gates[i];

            _room.AddFloorItem(
                FIRST_GATE + i,
                x,
                y,
                "gate",
                definitionId: 658,
                canWalk: false,
                canStack: false,
                createLogic: (factory, ctx) => new FurnitureGateLogic(factory, ctx)
            );
        }

        _room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
        (
            await _room.SaveAsync<UpdateTriggerMessage>(
                1,
                stuffIds: [CLICK_ME],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        (int Move, int Rotate)[] effects =
        [
            (0, TURN_CLOCKWISE),
            (STEP_SOUTH, 0),
            (0, TURN_CLOCKWISE),
            (STEP_SOUTH, 0),
            (STEP_SOUTH, 0),
            (0, TURN_CLOCKWISE),
        ];

        for (var i = 0; i < effects.Length; i++)
        {
            var box = FIRST_EFFECT + i;

            _room.AddBox<WiredActionMoveRotateFurni>(box, 0, 0, "wf_act_move_rotate");
            (
                await _room.SaveAsync<UpdateActionMessage>(
                    box,
                    intParams: [effects[i].Move, effects[i].Rotate],
                    stuffIds: [SOFA],
                    furniSources:
                    [
                        [WiredFurniSourceType.SelectedItems],
                    ],
                    definitionSpecifics: [0]
                )
            )
                .Should()
                .BeTrue();
        }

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

    private async Task TickAsync(int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            _now += 1_000;
            await Wired.ProcessWiredAsync(_now, dormant: false, Ct);
        }
    }
}
