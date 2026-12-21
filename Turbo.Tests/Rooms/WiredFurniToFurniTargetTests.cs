using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// W1 action.34.R8: Move Furni To Furni with several destinations draws one at random each
/// firing (official client capture 2026-10-24, W1 lab, 8 firings over 3 destinations). Ours always
/// took the first. W1 action.3.E6: Match To Snapshot stores a four-int save as
/// [state, direction, position, altitude, 0] (2/2); ours kept the fifth at its fresh 1.
/// </summary>
public sealed class WiredFurniToFurniTargetTests
{
    private const int MOVER = 20;
    private const int OTHER_MOVER = 21;

    private readonly WiredRoom _room = new(10, 10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_of_several_destinations_is_drawn_at_random()
    {
        _room.AddFloorItem(MOVER, 1, 1);
        _room.AddFloorItem(30, 3, 7);
        _room.AddFloorItem(31, 5, 7);
        _room.AddFloorItem(32, 7, 7);

        var box = _room.AddBox<WiredActionFurniToFurni>(1, 0, 0, "wf_act_furni_to_furni");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                1,
                stuffIds: [MOVER],
                stuffIds2: [30, 31, 32],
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

        var landed = new HashSet<int>();

        for (var i = 0; i < 30; i++)
        {
            _room.Map.MoveFloorItem(_room.FloorItem(MOVER), _room.Map.ToIdx(1, 1));

            await box.ExecuteAsync(
                new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct },
                Ct
            );

            landed.Add(_room.FloorItem(MOVER).X);
        }

        landed.Should().BeSubsetOf([3, 5, 7]).And.HaveCountGreaterThan(1);
    }

    // Seen on Habbo (2026-12-14, qlab-ctx15 c, qlab-ctx16 a, b, d): two lamps sent onto one
    // tile, and the one that landed was either, whichever order they were picked in.
    [Fact]
    public async Task Of_two_movers_onto_one_tile_either_may_be_the_one_that_lands()
    {
        var box = await BuildAsync(targets: [30]);
        var landed = new HashSet<int>();

        for (var i = 0; i < 60 && landed.Count < 2; i++)
        {
            await FireAsync(box);

            var there = new[] { MOVER, OTHER_MOVER }
                .Where(id => (_room.FloorItem(id).X, _room.FloorItem(id).Y) == (3, 7))
                .ToList();

            there.Should().ContainSingle();
            landed.Add(there[0]);
        }

        landed.Should().BeEquivalentTo([MOVER, OTHER_MOVER]);
    }

    // Seen on Habbo (2026-12-14, qlab-ctx15 e): two lamps sent onto two tiles took one each, 6
    // times of 6, either way round.
    [Fact]
    public async Task Two_movers_take_one_of_two_tiles_each()
    {
        var box = await BuildAsync(targets: [30, 31]);
        var firstTook = new HashSet<int>();

        for (var i = 0; i < 60 && firstTook.Count < 2; i++)
        {
            await FireAsync(box);

            var tiles = new[] { MOVER, OTHER_MOVER }.Select(id => _room.FloorItem(id).X).ToList();

            tiles.Should().BeEquivalentTo([3, 5]);
            firstTook.Add(tiles[0]);
        }

        firstTook.Should().BeEquivalentTo([3, 5]);
    }

    // Seen on Habbo (official client capture 2026-12-21, WIRED TEST): three boxes, which take
    // furni on top, sent onto two others all moved, one target taking two, 10 firings of 10;
    // four onto two put two on each, 8 of 8; three onto three put one on each, 24 of 24.
    [Fact]
    public async Task Movers_past_the_number_of_targets_take_them_again_in_turn()
    {
        int[] movers = [MOVER, OTHER_MOVER, 22];

        for (var i = 0; i < movers.Length; i++)
            _room.AddFloorItem(movers[i], 1, 1 + 2 * i);

        _room.AddFloorItem(30, 3, 7);
        _room.AddFloorItem(31, 5, 7);

        var box = _room.AddBox<WiredActionFurniToFurni>(1, 0, 0, "wf_act_furni_to_furni");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                1,
                stuffIds: movers,
                stuffIds2: [30, 31],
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

        for (var firing = 0; firing < 10; firing++)
        {
            for (var i = 0; i < movers.Length; i++)
                _room.Map.MoveFloorItem(_room.FloorItem(movers[i]), _room.Map.ToIdx(1, 1 + 2 * i));

            await box.ExecuteAsync(
                new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct },
                Ct
            );

            var landed = movers.Select(id => _room.FloorItem(id).X).GroupBy(x => x).ToList();

            landed.Select(x => x.Key).Should().BeEquivalentTo([3, 5]);
            landed.Select(x => x.Count()).Should().BeEquivalentTo([1, 2]);
        }
    }

    /// <summary>Two lamps nothing may be put on, and Furni To Furni sending both onto walkable tiles.</summary>
    private async Task<WiredActionFurniToFurni> BuildAsync(int[] targets)
    {
        _room.AddFloorItem(MOVER, 1, 1, canWalk: false, canStack: false);
        _room.AddFloorItem(OTHER_MOVER, 1, 3, canWalk: false, canStack: false);
        _room.AddFloorItem(30, 3, 7);
        _room.AddFloorItem(31, 5, 7);

        var box = _room.AddBox<WiredActionFurniToFurni>(1, 0, 0, "wf_act_furni_to_furni");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                1,
                stuffIds: [MOVER, OTHER_MOVER],
                stuffIds2: targets,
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

        return box;
    }

    private async Task FireAsync(WiredActionFurniToFurni box)
    {
        _room.Map.MoveFloorItem(_room.FloorItem(MOVER), _room.Map.ToIdx(1, 1));
        _room.Map.MoveFloorItem(_room.FloorItem(OTHER_MOVER), _room.Map.ToIdx(1, 3));

        await box.ExecuteAsync(
            new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct },
            Ct
        );
    }

    [Fact]
    public async Task Match_to_snapshot_stores_a_four_int_save_with_its_fifth_as_0()
    {
        _room.AddFloorItem(MOVER, 1, 1);

        var box = _room.AddBox<WiredActionMatchToSnapshot>(1, 0, 0, "wf_act_match_to_sshot");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                1,
                intParams: [0, 1, 1, 0],
                stuffIds: [MOVER],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        box.GetSnapshot().IntParams.Should().Equal(0, 1, 1, 0, 0);
    }

    // W2 action.3.E13 (2/2): a save that sends the fifth int as 1 stores it as 0 too. Ours kept 1.
    [Fact]
    public async Task Match_to_snapshot_stores_a_fifth_int_sent_as_1_as_0()
    {
        _room.AddFloorItem(MOVER, 1, 1);

        var box = _room.AddBox<WiredActionMatchToSnapshot>(1, 0, 0, "wf_act_match_to_sshot");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                1,
                intParams: [0, 1, 1, 1, 1],
                stuffIds: [MOVER],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        box.GetSnapshot().IntParams.Should().Equal(0, 1, 1, 1, 0);
    }
}
