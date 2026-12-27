using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Movements;
using Turbo.Furniture.Providers;
using Turbo.Inventory.Factories;
using Turbo.Inventory.Grains;
using Turbo.Inventory.Grains.Modules;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Inventory.Factories;
using Turbo.Primitives.Pets.Providers;

namespace Turbo.Tests.Support;

/// <summary>
/// A player's inventory grain, freshly activated, with its real furniture, pet and bot sections
/// over a test database: a purchase hands over all three, whatever it holds. The definitions and
/// the pet breeds are the fakes'.
/// </summary>
internal static class TestInventory
{
    public static InventoryGrain Create(
        Fakes fakes,
        SqliteDb db,
        int playerId,
        IAssetMovementRecorder? recorder = null
    )
    {
        var grain = GrainHarness.Create<InventoryGrain>(fakes, db, playerId);
        var state = GrainHarness.Get<InventoryLiveState>(grain);
        var definitions = fakes.Create<IFurnitureDefinitionProvider>();

        GrainHarness.Replace(
            grain,
            new InventoryFurniModule(
                grain,
                state,
                db,
                TestCustody.Over(db, recorder),
                new InventoryFurnitureLoader(
                    db,
                    definitions,
                    new StuffDataFactory(NullLogger<IStuffDataFactory>.Instance),
                    NullLogger<IInventoryFurnitureLoader>.Instance
                ),
                definitions,
                NullLogger.Instance
            )
        );
        GrainHarness.Replace(
            grain,
            new InventoryPetModule(
                grain,
                state,
                db,
                fakes.Create<IPetBreedProvider>(),
                NullLogger.Instance
            )
        );
        GrainHarness.Replace(grain, new InventoryBotModule(grain, state, db, NullLogger.Instance));

        return grain;
    }
}
