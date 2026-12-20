using FluentAssertions;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The number the client knows a furni by is its definition's id: the furnidata lists the furni
/// under it (<c>FurnitureDataWriterTests</c>), so a packet that names a furni's type carries it,
/// and a type the client sends is a definition's id - of the kind the client said, floor or wall.
/// </summary>
public sealed class FurniTypeIdTests
{
    private const int CHAIR = 4711;
    private const int POSTER = 4712;

    private readonly WiredRoom _room = new(8, 8);

    [Fact]
    public void A_floor_item_in_a_room_is_sent_with_its_definitions_id()
    {
        var item = _room.AddFloorItem(1, 3, 3, definitionId: CHAIR);
        var packet = PacketHarness.Encode(
            new ObjectAddMessageComposer { FloorItem = item.GetSnapshot() }
        );

        (packet.PopInt(), packet.PopInt()).Should().Be((1, CHAIR));
    }

    [Fact]
    public void A_wall_item_in_a_room_is_sent_with_its_definitions_id()
    {
        var item = _room.AddWallItem(2, definitionId: POSTER);
        var packet = PacketHarness.Encode(
            new ItemAddMessageComposer { WallItem = item.GetSnapshot() }
        );

        (packet.PopString(), packet.PopInt()).Should().Be(("2", POSTER));
    }

    [Theory]
    [InlineData(ProductType.Floor, CHAIR, true)]
    [InlineData(ProductType.Wall, POSTER, true)]
    // The id of a furni of the other kind names nothing: the client says which kind it means.
    [InlineData(ProductType.Wall, CHAIR, false)]
    [InlineData(ProductType.Floor, POSTER, false)]
    [InlineData(ProductType.Floor, 1, false)]
    public void A_type_the_client_sends_is_the_id_of_a_definition_of_that_kind(
        ProductType type,
        int typeId,
        bool found
    )
    {
        var chair = _room.AddFloorItem(1, 3, 3, definitionId: CHAIR).Definition;
        var poster = _room.AddWallItem(2, definitionId: POSTER).Definition;
        var fakes = new Fakes();

        fakes.Handlers[nameof(IFurnitureDefinitionProvider.TryGetDefinition)] = call =>
            (int)call.Args[0]! switch
            {
                CHAIR => chair,
                POSTER => poster,
                _ => (FurnitureDefinitionSnapshot?)null,
            };

        var definition = fakes
            .Create<IFurnitureDefinitionProvider>()
            .TryGetDefinition(type, typeId);

        (definition?.Id).Should().Be(found ? typeId : null);
    }
}
