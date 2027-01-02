using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Assets.Nitro;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Figures;
using Turbo.Gamedata.Files;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Habbo;
using Turbo.Gamedata.Plugins;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Settings;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// A hotel's clothing over a test database and an asset folder: the bundles it keeps, its figure
/// data and the files the client is sent of them, with what Habbo ships as a test has it.
/// </summary>
internal sealed class FigureHotel : IDisposable
{
    private const string FIGURE_DATA = """
        <figuredata>
          <colors><palette id="3"><color id="10" index="0" club="0" selectable="1">FFFFFF</color></palette></colors>
          <sets>
            <settype type="ch" paletteid="3" mand_m_0="1" mand_f_0="1" mand_m_1="0" mand_f_1="1">
              <set id="210" gender="U" club="0" colorable="1" selectable="1" preselectable="0">
                <part id="210" type="ch" colorable="1" index="0" colorindex="1"/>
                <part id="210" type="ls" colorable="1" index="0" colorindex="1"/>
              </set>
              SET
            </settype>
          </sets>
        </figuredata>
        """;

    private int _bundleId = 1000;

    /// <param name="retry">Told of what its bundles and figure data bring, for a test that installs packs.</param>
    public FigureHotel(IPackRetry? retry = null)
    {
        var config = Options.Create(new GamedataConfig());

        Files = new GamedataFileService(
            Db,
            config,
            new FurnitureOfferCatalog(
                Fakes.Create<ICatalogSnapshotProvider<NormalCatalog>>(),
                Fakes.Create<ICatalogSnapshotProvider<BuildersClubCatalog>>()
            ),
            Fakes.Create<IServerSettings>(),
            TimeProvider.System,
            new LoadedPluginGamedata(),
            NullLogger<GamedataFileService>.Instance
        );
        Folder = new AssetFolder(Db, files: Files, writes: Writes);
        Assets = new AssetBundleService(
            Db,
            Options.Create(Folder.Config),
            Folder.Store,
            new AssetBundleChecks(Db, Options.Create(Folder.Config), Folder.Store),
            Folder.FigureLibraries,
            Folder.EffectLibraries,
            Folder.PetLibraries,
            TimeProvider.System,
            NullLogger<IAssetBundleService>.Instance,
            retry
        );
        FigureData = new FigureDataProvider(Db, config, TimeProvider.System);
        Figures = new GamedataFigureService(
            Db,
            config,
            Files,
            FigureData,
            new ClientFigureNumbers(Folder.Store, NullLogger<ClientFigureNumbers>.Instance),
            Folder.FigureLibraries,
            new HabboReleaseItems(Db, config),
            Writes,
            TimeProvider.System,
            NullLogger<GamedataFigureService>.Instance,
            retry
        );
    }

    public SqliteDb Db { get; } = new();

    public Fakes Fakes { get; } = new();

    public GamedataWriteLock Writes { get; } = new();

    public AssetFolder Folder { get; }

    public GamedataFileService Files { get; }

    public AssetBundleService Assets { get; }

    public FigureDataProvider FigureData { get; }

    public GamedataFigureService Figures { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Folder.Dispose();
        Db.Dispose();
    }

    /// <summary>Habbo's figure map lists a library and its file is taken in, as a sync does both.</summary>
    public async Task<NitroBundle> HabboShipsAsync(
        string name,
        params (string Type, int Number)[] parts
    )
    {
        await Folder.FigureLibraries.ListHabboAsync([(name, parts)], Ct);

        var kept = await Folder.FigureLibraries.KeepHabboAsync(name, Library(name, parts), Ct);

        Keep(
            name,
            AssetBundleSource.Habbo,
            await Folder.Store.WriteAsync(AssetBundleKind.Figure, name, kept, Ct)
        );

        return NitroBundle.Read(kept);
    }

    public Task<string> StoreAsync(string name, params (string Type, int Number)[] parts) =>
        Folder.Store.WriteAsync(AssetBundleKind.Figure, name, Library(name, parts), Ct);

    /// <summary>The row of a bundle whose file the store has.</summary>
    public void Keep(string name, AssetBundleSource source, string hash) =>
        Db.Insert(
            new AssetBundleEntity
            {
                Id = ++_bundleId,
                Kind = AssetBundleKind.Figure,
                Name = name,
                Revision = "1",
                Source = source,
                Hash = hash,
                UpdatedAt = DateTime.UtcNow,
            }
        );

    /// <summary>A clothing library that draws these parts, one picture each, with a sheet.</summary>
    public static byte[] Library(string name, params (string Type, int Number)[] parts)
    {
        var names = parts.Select(x => $"h_std_{x.Type}_{x.Number}_0_0").ToList();

        return NitroBundle
            .Create(
                new Dictionary<string, byte[]>
                {
                    [$"{name}.json"] = Encoding.UTF8.GetBytes(
                        new JsonObject
                        {
                            ["type"] = name,
                            ["assets"] = new JsonArray([
                                .. names.Select(x => new JsonObject { ["name"] = x }),
                            ]),
                        }.ToJsonString()
                    ),
                    [$"{name}_spritesheet.json"] = Encoding.UTF8.GetBytes(
                        new JsonObject
                        {
                            ["frames"] = new JsonObject(
                                names.Select(x => new KeyValuePair<string, JsonNode?>(
                                    $"{name}_{x}",
                                    new JsonObject()
                                ))
                            ),
                        }.ToJsonString()
                    ),
                }
            )
            .Write();
    }

    /// <summary>A version of Habbo's figure data with these pieces among its shirts.</summary>
    public int Version(int id, string sets)
    {
        var data = Encoding.UTF8.GetBytes(
            FIGURE_DATA.Replace("SET", sets, StringComparison.Ordinal)
        );

        Db.Insert(
            new HabboFigureVersionEntity
            {
                Id = id,
                Domain = "com",
                Hash = GamedataBytes.Hash(data),
                Content = GamedataBytes.Compress(data),
                SetCount = 1,
                ColorCount = 1,
                CheckedAt = DateTime.UtcNow,
            }
        );

        return id;
    }
}
