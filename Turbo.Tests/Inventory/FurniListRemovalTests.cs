using FluentAssertions;
using Turbo.Primitives.Inventory.Grains;
using Turbo.Primitives.Messages.Outgoing.Inventory.Furni;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Movements.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Inventory;

/// <summary>
/// Furni leaving the inventory is one message to its owner: <c>FurniListRemove</c> for one item,
/// <c>FurniListRemoveMultiple</c> naming all of several. The client handles the second once,
/// where it updates its grid, selection and buttons per item for each single removal (Flash
/// <c>FurniModel.removeFurnis</c> against <c>removeFurni</c>); Turbo sent a single removal per
/// item for every batch.
/// </summary>
public sealed class FurniListRemovalTests : IDisposable
{
    private const int OWNER = 8;
    private const int CHAIR = 1;

    private readonly FurnitureWorld _world = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FurniListRemovalTests()
    {
        _world.AddPlayer(OWNER, "owner");
        _world.AddDefinition(CHAIR, "chair", "default_floor");
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task Several_items_used_up_together_leave_in_one_message()
    {
        var inventory = await _world.NewInventoryAsync(OWNER, Ct);
        var ids = await GrantChairsAsync(inventory, 3);

        (await inventory.ConsumeAllFurnitureAsync([.. ids], Cause(), Ct)).Should().HaveCount(3);

        _world
            .Fakes.SentToPlayer<FurniListRemoveMultipleEventMessageComposer>(OWNER)
            .Should()
            .ContainSingle()
            .Which.ItemIds.Should()
            .Equal(ids);
        _world.Fakes.SentToPlayer<FurniListRemoveEventMessageComposer>(OWNER).Should().BeEmpty();
    }

    [Fact]
    public async Task Several_items_handed_over_together_leave_in_one_message()
    {
        var inventory = await _world.NewInventoryAsync(OWNER, Ct);
        var ids = await GrantChairsAsync(inventory, 2);

        await inventory.ReleaseFurnitureAsync([.. ids, new RoomObjectId(999)], Ct);

        _world
            .Fakes.SentToPlayer<FurniListRemoveMultipleEventMessageComposer>(OWNER)
            .Should()
            .ContainSingle()
            .Which.ItemIds.Should()
            .Equal(ids, "an item the inventory does not hold is not named");
        _world.Fakes.SentToPlayer<FurniListRemoveEventMessageComposer>(OWNER).Should().BeEmpty();
    }

    [Fact]
    public async Task One_item_leaving_is_a_single_removal()
    {
        var inventory = await _world.NewInventoryAsync(OWNER, Ct);
        var ids = await GrantChairsAsync(inventory, 2);

        await inventory.ReleaseFurnitureAsync([ids[0], new RoomObjectId(999)], Ct);
        (await inventory.ConsumeFurnitureAsync(ids[1], Cause(), Ct)).Should().NotBeNull();

        _world
            .Fakes.SentToPlayer<FurniListRemoveEventMessageComposer>(OWNER)
            .Select(x => x.ItemId)
            .Should()
            .Equal(ids);
        _world
            .Fakes.SentToPlayer<FurniListRemoveMultipleEventMessageComposer>(OWNER)
            .Should()
            .BeEmpty();
    }

    private static async Task<List<RoomObjectId>> GrantChairsAsync(
        IInventoryGrain inventory,
        int count
    )
    {
        var ids = new List<RoomObjectId>(count);

        for (var i = 0; i < count; i++)
            ids.Add((await inventory.GrantFurnitureAsync(CHAIR, null, Cause(), Ct))!.ItemId);

        return ids;
    }

    private static MovementCause Cause() => MovementCause.New(MovementCauses.STAFF_GIVE_ITEM, 1);
}
