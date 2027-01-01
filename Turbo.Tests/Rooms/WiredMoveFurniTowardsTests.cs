using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Move Furni Towards" as Habbo's furni went (official client capture 2026-12-23, WIRED TEST):
/// each case is a recording, its tiles counted from the target's.
/// </summary>
public sealed class WiredMoveFurniTowardsTests
{
    private const int USER = 5;
    private const int OTHER = 6;
    private const int BOX = 1;
    private const int MOVER = 40;
    private const int TARGET = 41;
    private const int CENTER = 10;
    private const int ALL_THE_WAY = 100;

    private readonly WiredStacks _stacks = new(20, 20);

    private WiredRoom Room => _stacks.Room;

    public WiredMoveFurniTowardsTests() => Room.Enter(USER, 0, 19);

    /// <summary>
    /// Where the furni starts, the solid furni in its way, and the tile it was on after a firing
    /// of one tile, of two, and so on until it stood beside the target.
    /// </summary>
    public static TheoryData<string, int[], int[][], int[][]> Ways =>
        new()
        {
            {
                "open, straight",
                [-3, 0],
                [],
                [
                    [-2, 0],
                    [-1, 0],
                ]
            },
            {
                "open, diagonal",
                [3, 3],
                [],
                [
                    [2, 2],
                    [1, 1],
                ]
            },
            {
                "one in the way",
                [-4, 0],
                [
                    [-2, 0],
                ],
                [
                    [-3, 0],
                    [-2, -1],
                    [-1, 0],
                ]
            },
            {
                "a wall of three",
                [-4, 0],
                [
                    [-2, -1],
                    [-2, 0],
                    [-2, 1],
                ],
                [
                    [-3, -1],
                    [-2, -2],
                    [-1, -1],
                ]
            },
            {
                "two, one row off",
                [-4, -1],
                [
                    [-2, -1],
                    [-2, 0],
                ],
                [
                    [-3, 0],
                    [-2, 1],
                    [-1, 0],
                ]
            },
            {
                "out of a pocket",
                [-4, 0],
                [
                    [-2, -2],
                    [-2, -1],
                    [-2, 0],
                    [-2, 1],
                    [-2, 2],
                    [-3, -2],
                    [-3, 2],
                ],
                [
                    [-4, -1],
                    [-4, -2],
                    [-3, -3],
                    [-2, -3],
                    [-1, -2],
                    [0, -1],
                ]
            },
            {
                "no diagonal between two",
                [-3, -3],
                [
                    [-1, -2],
                    [-2, -1],
                ],
                [
                    [-3, -2],
                    [-3, -1],
                    [-2, 0],
                    [-1, 0],
                ]
            },
            {
                "a diagonal past one",
                [-3, -3],
                [
                    [-1, -2],
                ],
                [
                    [-2, -2],
                    [-1, -1],
                ]
            },
            {
                "one on the diagonal",
                [-4, -4],
                [
                    [-2, -2],
                ],
                [
                    [-3, -3],
                    [-3, -2],
                    [-2, -1],
                    [-1, 0],
                ]
            },
            {
                "two, the lower side",
                [-4, 0],
                [
                    [-2, 0],
                    [-2, -1],
                ],
                [
                    [-3, 0],
                    [-2, 1],
                    [-1, 0],
                ]
            },
            {
                "between two onto the target",
                [-4, 0],
                [
                    [-1, -1],
                    [-3, 0],
                    [2, -3],
                    [3, 0],
                    [0, 1],
                    [-1, 0],
                    [-2, -2],
                    [-2, 0],
                ],
                [
                    [-3, 1],
                    [-2, 1],
                    [-1, 1],
                ]
            },
            {
                "from below",
                [-4, 3],
                [
                    [-3, 4],
                    [-2, 0],
                    [-2, -4],
                    [-2, 2],
                    [0, 1],
                    [-1, 0],
                    [3, -2],
                ],
                [
                    [-3, 2],
                    [-2, 1],
                    [-1, 1],
                ]
            },
            {
                "scattered, 1",
                [-4, -3],
                [
                    [2, 2],
                    [-3, 4],
                    [-2, -1],
                    [1, 1],
                    [0, 2],
                    [1, 2],
                    [-2, 1],
                ],
                [
                    [-3, -2],
                    [-2, -2],
                    [-1, -1],
                ]
            },
            {
                "scattered, 2",
                [-4, -2],
                [
                    [-1, 0],
                    [0, -1],
                    [-3, 1],
                    [1, -1],
                    [1, -3],
                    [-2, -1],
                    [3, -3],
                ],
                [
                    [-3, -2],
                    [-2, -2],
                    [-1, -1],
                ]
            },
            {
                "scattered, 3",
                [1, -4],
                [
                    [-1, 2],
                    [-4, 2],
                    [-1, 4],
                    [-4, -1],
                    [0, -1],
                    [-3, -3],
                    [2, -4],
                ],
                [
                    [1, -3],
                    [1, -2],
                    [1, -1],
                ]
            },
            {
                "scattered, 4",
                [-4, 3],
                [
                    [-2, -4],
                    [3, 0],
                    [0, -3],
                    [0, -2],
                    [1, -2],
                    [-2, 1],
                    [-1, 3],
                ],
                [
                    [-3, 2],
                    [-2, 2],
                    [-1, 1],
                ]
            },
        };

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task A_furni_goes_the_way_Habbos_went(
        string way,
        int[] start,
        int[][] solid,
        int[][] tiles
    )
    {
        for (var i = 0; i < tiles.Length; i++)
            (await MoveAsync(start, solid, i + 1))
                .Should()
                .Be((tiles[i][0], tiles[i][1]), $"{way}: {i + 1} tiles");

        (await MoveAsync(start, solid, ALL_THE_WAY))
            .Should()
            .Be((tiles[^1][0], tiles[^1][1]), $"{way}: it stops beside the target");
    }

    // Recorded with a solid furni two tiles above the target. The furni's own tiles are what must
    // not be on the target, so where it stops depends on its size.
    [Theory]
    [InlineData(2, 1, -6, 0, -2, 0)]
    [InlineData(2, 1, -6, -1, -2, 0)]
    [InlineData(2, 1, -6, -2, -2, 0)]
    [InlineData(2, 1, -6, 2, -2, 0)]
    [InlineData(2, 1, -5, -5, -1, -1)]
    [InlineData(2, 1, 5, 1, 1, 0)]
    [InlineData(2, 1, 0, -6, 0, -1)]
    [InlineData(2, 2, -6, 0, -2, 0)]
    [InlineData(2, 2, -6, -1, -2, -1)]
    [InlineData(2, 2, -6, -3, -2, -1)]
    [InlineData(2, 2, -6, 2, -2, 0)]
    [InlineData(2, 2, -5, -5, -2, -2)]
    [InlineData(2, 2, 5, 1, 1, 0)]
    [InlineData(2, 2, 0, -6, 1, -2)]
    [InlineData(2, 2, 1, 6, 0, 1)]
    [InlineData(2, 2, -5, 5, -1, 1)]
    [InlineData(2, 2, 5, -5, 1, -1)]
    public async Task A_big_furni_stops_with_none_of_its_tiles_on_the_target(
        int width,
        int length,
        int x,
        int y,
        int stopsX,
        int stopsY
    ) =>
        (
            await MoveAsync(
                [x, y],
                [
                    [0, -2],
                ],
                ALL_THE_WAY,
                width,
                length
            )
        )
            .Should()
            .Be((stopsX, stopsY));

    // A colour tile and a party block took the furni, a floor switch did not; a 2x2 furni went on
    // until it stood on the target's own tile.
    [Theory]
    [InlineData(1, -4, 0)]
    [InlineData(1, 4, 3)]
    [InlineData(2, -6, 0)]
    [InlineData(2, 5, 5)]
    public async Task A_furni_goes_onto_a_target_that_takes_it(int size, int x, int y) =>
        (await MoveAsync([x, y], [], ALL_THE_WAY, size, size, targetTakesFurni: true))
            .Should()
            .Be((0, 0));

    // A sofa of three tiles: it goes to the first of them, round the others.
    [Theory]
    [InlineData(5, 0, 1, -1)]
    [InlineData(-5, 0, -1, 0)]
    [InlineData(1, -5, 0, -1)]
    [InlineData(2, 5, 0, 1)]
    [InlineData(0, 5, 0, 1)]
    [InlineData(5, 5, 1, 1)]
    [InlineData(5, -3, 1, -1)]
    public async Task A_furni_goes_to_the_first_tile_of_a_big_target(
        int x,
        int y,
        int stopsX,
        int stopsY
    ) => (await MoveAsync([x, y], [], ALL_THE_WAY, targetWidth: 3)).Should().Be((stopsX, stopsY));

    [Fact]
    public async Task A_user_in_the_way_is_walked_round()
    {
        Room.Enter(OTHER, CENTER - 2, CENTER);

        (await MoveAsync([-4, 0], [], 2, room: _stacks)).Should().Be((-2, -1));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(101, 3)]
    public async Task Tiles_outside_one_to_a_hundred_are_pulled_into_it(int tiles, int moved) =>
        (await MoveAsync([-4, 0], [], tiles)).Should().Be((-4 + moved, 0));

    [Fact]
    public async Task A_save_without_tiles_moves_one()
    {
        Room.AddFloorItem(MOVER, CENTER - 4, CENTER);
        Room.AddFloorItem(TARGET, CENTER, CENTER, canStack: false);

        await AddBoxAsync(_stacks, [0]);
        await _stacks.FireAsync(USER);

        TileOfMover(_stacks).Should().Be((-3, 0));
    }

    // 8 firings at three furni went to all of them, and so did 8 at a user and a bot.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Of_several_targets_one_is_drawn_every_firing(bool atUsers)
    {
        Room.Enter(OTHER, 19, 0);
        Room.AddFloorItem(MOVER, CENTER, CENTER);
        Room.AddFloorItem(TARGET, 0, CENTER, canStack: false);
        Room.AddFloorItem(TARGET + 1, 19, CENTER, canStack: false);
        await _stacks.AddTriggerAsync(0, 0);
        Room.AddBox<WiredSelectorEntitiesByType>(BOX + 1, 0, 0, "wf_slc_users_bytype");
        (await Room.SaveAsync<UpdateSelectorMessage>(BOX + 1, [(int)WiredUserTypeFlags.Player]))
            .Should()
            .BeTrue();
        Room.AddBox<WiredActionMoveFurniTowards>(BOX, 0, 0, "wf_act_move_furni_towards");
        (
            await Room.SaveAsync<UpdateActionMessage>(
                BOX,
                [atUsers ? 1 : 0, 1],
                stuffIds: [MOVER],
                stuffIds2: [TARGET, TARGET + 1],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                    [WiredFurniSourceType.SecondaryItems],
                ],
                playerSources:
                [
                    [WiredPlayerSourceType.SelectorUsers],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();
        await _stacks.BuildAsync(0, 0);

        var sides = new HashSet<bool>();

        for (var i = 0; i < 60 && sides.Count < 2; i++)
        {
            var before = TileOfMover(_stacks).X;
            await _stacks.FireAsync(USER);
            sides.Add(TileOfMover(_stacks).X > before);
        }

        sides.Should().HaveCount(2, "both targets are gone to, and not only the first");
    }

    // "Can Perform Movements" passed for a furni beside its target and for none to go to, and
    // failed for a target walled in.
    [Theory]
    [InlineData("beside", true)]
    [InlineData("no target", true)]
    [InlineData("walled in", false)]
    public async Task Only_a_target_it_cannot_reach_is_a_movement_it_cannot_perform(
        string where,
        bool canPerform
    )
    {
        Room.AddFloorItem(MOVER, where == "beside" ? CENTER - 1 : CENTER - 4, CENTER);

        if (where != "no target")
            Room.AddFloorItem(TARGET, CENTER, CENTER, canStack: false);
        if (where == "walled in")
            AddSolid(
                Room,
                [
                    [-1, -1],
                    [-1, 0],
                    [-1, 1],
                    [0, -1],
                    [0, 1],
                    [1, -1],
                    [1, 0],
                    [1, 1],
                ]
            );

        var before = TileOfMover(_stacks);

        Room.AddBox<WiredConditionValidMoves>(BOX + 1, 0, 0, "wf_cnd_valid_moves");
        (await Room.SaveAsync<UpdateConditionMessage>(BOX + 1)).Should().BeTrue();
        await AddBoxAsync(_stacks, [0, 1], hasTarget: where != "no target");
        await _stacks.AddActionAsync<WiredActionGiveUserEffect>(
            0,
            0,
            "wf_act_give_user_effect",
            [5, 0]
        );
        await _stacks.FireAsync(USER);

        TileOfMover(_stacks).Should().Be(before);
        Room.Avatars[USER].WiredEffectId.Should().Be(canPerform ? 5 : 0);
    }

    /// <summary>One firing in a room of its own (or <paramref name="room"/>), and where the furni ends.</summary>
    private static async Task<(int X, int Y)> MoveAsync(
        int[] start,
        int[][] solid,
        int tiles,
        int width = 1,
        int length = 1,
        int targetWidth = 1,
        bool targetTakesFurni = false,
        WiredStacks? room = null
    )
    {
        var stacks = room ?? new WiredStacks(20, 20);

        if (room is null)
            stacks.Room.Enter(USER, 0, 19);

        stacks.Room.AddFloorItem(
            MOVER,
            CENTER + start[0],
            CENTER + start[1],
            width: width,
            length: length
        );
        stacks.Room.AddFloorItem(
            TARGET,
            CENTER,
            CENTER,
            width: targetWidth,
            canStack: targetTakesFurni
        );
        AddSolid(stacks.Room, solid);
        await AddBoxAsync(stacks, [0, tiles]);

        await stacks.FireAsync(USER);

        return TileOfMover(stacks);
    }

    private static async Task AddBoxAsync(
        WiredStacks stacks,
        int[] intParams,
        bool hasTarget = true
    )
    {
        await stacks.AddTriggerAsync(0, 0);
        stacks.Room.AddBox<WiredActionMoveFurniTowards>(BOX, 0, 0, "wf_act_move_furni_towards");
        (
            await stacks.Room.SaveAsync<UpdateActionMessage>(
                BOX,
                intParams,
                stuffIds: [MOVER],
                stuffIds2: hasTarget ? [TARGET] : [],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                    [WiredFurniSourceType.SecondaryItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();
        await stacks.BuildAsync(0, 0);
    }

    private static void AddSolid(WiredRoom room, int[][] tiles)
    {
        for (var i = 0; i < tiles.Length; i++)
            room.AddFloorItem(50 + i, CENTER + tiles[i][0], CENTER + tiles[i][1], canStack: false);
    }

    private static (int X, int Y) TileOfMover(WiredStacks stacks)
    {
        var mover = stacks.Room.FloorItem(MOVER);

        return (mover.X - CENTER, mover.Y - CENTER);
    }
}
