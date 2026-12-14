using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Habbo's wired moves a Battle Banzai or a Freeze tile onto the bare floor only. Sent by Furni
/// To Furni onto a tile of either game, a floor switch, a chair, a lamp or a stack of boxes, it
/// stayed where it was, while a lamp, a chair and a floor switch landed on those tiles (seen on
/// Habbo 2026-12-14, qlab-ctx13 d6, qlab-ctx15 b2 and t1, qlab-ctx16 k and t, qlab-ctx17). Ours
/// stacked the tile on whatever let furni be stacked on it.
/// </summary>
public sealed class WiredGameTileMoveTests
{
    private const int MOVER = 20;
    private const int TARGET = 30;

    private readonly WiredRoom _room = new(10, 10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_Freeze_tile_is_not_moved_onto_another_furni()
    {
        _room.AddBox<FurnitureFreezeTileLogic>(MOVER, 1, 1, FurnitureFreezeTileLogic.CLASSNAME);
        _room.AddBox<FurnitureFreezeTileLogic>(TARGET, 5, 7, FurnitureFreezeTileLogic.CLASSNAME);

        await SendMoverOntoTargetAsync();

        (_room.FloorItem(MOVER).X, _room.FloorItem(MOVER).Y).Should().Be((1, 1));
    }

    [Fact]
    public async Task A_Battle_Banzai_tile_is_not_moved_onto_another_furni()
    {
        _room.AddBox<FurnitureBattleBanzaiTileLogic>(
            MOVER,
            1,
            1,
            FurnitureBattleBanzaiTileLogic.CLASSNAME
        );
        _room.AddFloorItem(TARGET, 5, 7);

        await SendMoverOntoTargetAsync();

        (_room.FloorItem(MOVER).X, _room.FloorItem(MOVER).Y).Should().Be((1, 1));
    }

    [Fact]
    public async Task Another_furni_is_moved_onto_a_game_tile()
    {
        _room.AddFloorItem(MOVER, 1, 1, canWalk: false, canStack: false);
        _room.AddBox<FurnitureFreezeTileLogic>(TARGET, 5, 7, FurnitureFreezeTileLogic.CLASSNAME);

        await SendMoverOntoTargetAsync();

        (_room.FloorItem(MOVER).X, _room.FloorItem(MOVER).Y).Should().Be((5, 7));
    }

    private async Task SendMoverOntoTargetAsync()
    {
        var box = _room.AddBox<WiredActionFurniToFurni>(1, 0, 0, "wf_act_furni_to_furni");

        (
            await _room.SaveAsync<UpdateActionMessage>(
                1,
                stuffIds: [MOVER],
                stuffIds2: [TARGET],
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
        await box.ExecuteAsync(
            new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct },
            Ct
        );
    }
}
