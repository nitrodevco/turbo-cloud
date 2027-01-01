using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Catalog.Providers;
using Turbo.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Gamedata.Habbo;
using Turbo.Habbo;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Rooms.Providers;

namespace Turbo.Tests.Support;

/// <summary>
/// The furni library (<see cref="GamedataFurnitureService"/>) over a test database, the hotel
/// around it faked: the logics the fakes say are registered
/// (<see cref="RegisteredLogics.RegisterLogics(Fakes, IReadOnlyList{string})"/>), no bundle store
/// and no installed pack unless a test brings one.
/// </summary>
internal static class TestFurniLibrary
{
    public static GamedataFurnitureService Create(
        SqliteDb db,
        Fakes fakes,
        GamedataWriteLock? writes = null,
        IAssetBundleStore? bundles = null,
        FurnitureBehaviourLibrary? behaviours = null,
        IPluginContentRetry? retry = null
    )
    {
        var config = Options.Create(new GamedataConfig());
        var definitions = fakes.Create<IFurnitureDefinitionProvider>();
        var logics = fakes.Create<IRoomObjectLogicProvider>();
        var offers = new FurnitureOfferCatalog(
            new CatalogSnapshotProvider<NormalCatalog>(
                db,
                NullLogger<ICatalogSnapshotProvider<NormalCatalog>>.Instance,
                definitions,
                CatalogType.Normal
            ),
            new CatalogSnapshotProvider<BuildersClubCatalog>(
                db,
                NullLogger<ICatalogSnapshotProvider<BuildersClubCatalog>>.Instance,
                definitions,
                CatalogType.BuildersClub
            )
        );
        var habboItems = new HabboReleaseItems(db, config);
        var furnitureFiles = new HabboFurnitureFiles(
            db,
            config,
            new HabboGamedataClient(
                fakes.Create<System.Net.Http.IHttpClientFactory>(),
                NullLogger<HabboGamedataClient>.Instance
            ),
            NullLogger<HabboFurnitureFiles>.Instance
        );

        behaviours ??= new FurnitureBehaviourLibrary();

        return new GamedataFurnitureService(
            db,
            config,
            definitions,
            fakes.Create<IGamedataFileService>(),
            offers,
            habboItems,
            furnitureFiles,
            new FurnitureStatusIndex(db, habboItems, furnitureFiles, offers, logics, behaviours),
            writes ?? new GamedataWriteLock(),
            logics,
            bundles ?? fakes.Create<IAssetBundleStore>(),
            behaviours,
            TimeProvider.System,
            NullLogger<GamedataFurnitureService>.Instance,
            retry
        );
    }
}
