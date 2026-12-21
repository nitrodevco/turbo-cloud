using System.Runtime.CompilerServices;
using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A Habbo's own placement or move at a way the furni cannot face (official client capture
/// 2026-12-21, WIRED TEST). A move is made and turns it to its furnidata default: a wired box
/// that faces 0 and 2, default 2, moved from 0 to 4 faced 2. A placement is refused, from the
/// inventory and from Builders Club alike, unless it asks for 0, which places it at its default:
/// a carpet that faces 2 and 4, default 4, asked for 0 went in at 4 and was refused at 6.
/// </summary>
public sealed class FurniDirectionTests
{
    private const int OWNER = 1;
    private const int OFFER = 9;
    private const int PLACED = 20;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ActionContext Owner => ActionContext.CreateForPlayer(OWNER, 1);

    [Theory]
    [InlineData(Rotation.East, Rotation.East)]
    [InlineData(Rotation.North, Rotation.South)]
    public async Task An_inventory_placement_faces_the_way_asked_or_its_default_for_a_0_it_lacks(
        Rotation asked,
        Rotation facing
    )
    {
        (await PlaceFromInventoryAsync(Carpet(), asked)).Should().BeTrue();

        Placed().Should().ContainSingle().Which.Rotation.Should().Be(facing);
    }

    [Theory]
    [InlineData(Rotation.West)]
    [InlineData(Rotation.NorthEast)]
    public async Task An_inventory_placement_at_another_way_it_lacks_is_refused(Rotation asked)
    {
        (await PlaceFromInventoryAsync(Carpet(), asked)).Should().BeFalse();

        Placed().Should().BeEmpty();
    }

    [Fact]
    public async Task A_builders_club_placement_at_a_way_it_lacks_is_refused_and_the_player_told()
    {
        _room.StubBuildersClubBorrow(Carpet(), OFFER, OWNER);

        (await BorrowAsync(Rotation.West)).Should().BeFalse();

        Placed().Should().BeEmpty();
        _room
            .Harness.Fakes.SentToPlayer<NotificationDialogMessageComposer>(OWNER)
            .Should()
            .ContainSingle()
            .Which.Parameters["message"]
            .Should()
            .Be(FurniturePlacementNotifications.CANT_SET_ITEM_MESSAGE);
    }

    [Fact]
    public async Task A_builders_club_placement_at_a_0_it_lacks_faces_its_default()
    {
        _room.StubBuildersClubBorrow(Carpet(), OFFER, OWNER);

        (await BorrowAsync(Rotation.North)).Should().BeTrue();

        Placed().Should().ContainSingle().Which.Rotation.Should().Be(Rotation.South);
    }

    [Theory]
    [InlineData(Rotation.East, Rotation.East)]
    [InlineData(Rotation.South, Rotation.East)]
    [InlineData(Rotation.West, Rotation.East)]
    public async Task A_move_to_a_way_it_lacks_is_made_and_turns_it_to_its_default(
        Rotation asked,
        Rotation facing
    )
    {
        // A box that faces 0 and 2, default 2, as wf_act_move_to_dir: its default is not its
        // first direction, and it stands facing the other.
        var box = _room.AddFloorItem(
            PLACED,
            2,
            2,
            directions: [Rotation.North, Rotation.East],
            defaultDirection: Rotation.East
        );

        (
            await _room
                .Harness.Module<RoomActionModule>()
                .MoveFloorItemByIdAsync(Owner, (RoomObjectId)PLACED, 3, 2, asked, Ct)
        )
            .Should()
            .BeTrue();

        (box.X, box.Y, box.Rotation).Should().Be((3, 2, facing));
    }

    /// <summary>A carpet that faces 2 and 4, default 4, as attic15_carpet.</summary>
    private FurnitureDefinitionSnapshot Carpet() =>
        WiredRoom.NewFloorItem(0, 0, 0).Definition with
        {
            Id = 30,
            SpriteId = 30,
            Directions = [Rotation.East, Rotation.South],
            DefaultDirection = Rotation.South,
        };

    private IEnumerable<IRoomFloorItem> Placed() =>
        _room
            .Harness.Module<RoomFurniModule>()
            .Items.OfType<IRoomFloorItem>()
            .Where(x => x.Definition.Id == 30);

    private async Task<bool> PlaceFromInventoryAsync(
        FurnitureDefinitionSnapshot definition,
        Rotation asked
    )
    {
        var item = new RoomFloorItem
        {
            ObjectId = PLACED,
            OwnerId = OWNER,
            OwnerName = "test",
            Definition = definition,
        };
        item.SetExtraData(null);
        _room.Harness.Fakes.Handlers["CreateFromFurnitureItemSnapshot"] = _ => item;

        return await _room
            .Harness.Module<RoomActionModule>()
            .PlaceFloorItemAsync(
                Owner,
                (FurnitureItemSnapshot)
                    RuntimeHelpers.GetUninitializedObject(typeof(FurnitureItemSnapshot)),
                3,
                3,
                asked,
                Ct
            );
    }

    private Task<bool> BorrowAsync(Rotation asked) =>
        _room
            .Harness.Module<RoomFurniModule>()
            .PlaceBuildersClubFloorItemAsync(Owner, 1, OFFER, "", 3, 3, asked, false, Ct);
}
