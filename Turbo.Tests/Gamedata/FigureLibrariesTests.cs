using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Assets.Conversion;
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
using Turbo.Primitives.Figures;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// A clothing part's number is one row's: a library whose part's number is taken is stored with
/// its pictures renamed to the next free one, and the figure map and the pieces name it by that.
/// </summary>
public sealed class FigureLibrariesTests : IDisposable
{
    private static readonly PlayerId STAFF = new(7);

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

    private const string HABBOS_20900 =
        """<set id="20900" gender="F" club="2" colorable="0" selectable="1" preselectable="0"><part id="20900" type="ch" colorable="0" index="0" colorindex="0"/></set>""";

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly AssetFolder _folder;
    private readonly GamedataFileService _files;
    private readonly AssetBundleService _assets;
    private readonly GamedataFigureService _figures;
    private int _bundleId = 1000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FigureLibrariesTests()
    {
        var config = Options.Create(new GamedataConfig());
        var writes = new GamedataWriteLock();

        _files = new GamedataFileService(
            _db,
            config,
            new FurnitureOfferCatalog(
                _fakes.Create<ICatalogSnapshotProvider<NormalCatalog>>(),
                _fakes.Create<ICatalogSnapshotProvider<BuildersClubCatalog>>()
            ),
            _fakes.Create<IServerSettings>(),
            TimeProvider.System,
            new LoadedPluginGamedata(),
            NullLogger<GamedataFileService>.Instance
        );
        _folder = new AssetFolder(_db, files: _files, writes: writes);
        _assets = new AssetBundleService(
            _db,
            Options.Create(_folder.Config),
            _folder.Store,
            new AssetBundleChecks(_db, Options.Create(_folder.Config), _folder.Store),
            _folder.FigureLibraries,
            _folder.EffectLibraries,
            _folder.PetLibraries,
            TimeProvider.System,
            NullLogger<IAssetBundleService>.Instance
        );
        _figures = new GamedataFigureService(
            _db,
            config,
            _files,
            _fakes.Create<IFigureDataProvider>(),
            new ClientFigureNumbers(_folder.Store, NullLogger<ClientFigureNumbers>.Instance),
            _folder.FigureLibraries,
            new HabboReleaseItems(_db, config),
            writes,
            TimeProvider.System,
            NullLogger<GamedataFigureService>.Instance
        );
    }

    public void Dispose()
    {
        _folder.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task an_uploads_parts_are_stored_under_numbers_of_the_hotels_own()
    {
        await HabboShipsAsync("shirt_U_habbo", ("ch", 77), ("ls", 77));

        // The hotel's own shirt was drawn under 77 too, and under 78, which nothing has yet: a later
        // release of Habbo's may use it.
        var mine = Library("shirt_U_mine", ("ch", 77), ("ls", 77), ("ch", 78));

        await UploadAsync("shirt_U_mine", mine);

        // 77's two parts move together.
        (await StoredPartsAsync("shirt_U_mine"))
            .Should()
            .Equal(("ch", 20_000), ("ls", 20_000), ("ch", 20_001));
        (await MapAsync())["shirt_U_mine"]
            .Should()
            .BeEquivalentTo(["ch 20000", "ls 20000", "ch 20001"]);
        (await MapAsync())["shirt_U_habbo"].Should().BeEquivalentTo(["ch 77", "ls 77"]);

        // The same file again is the same parts: the numbers they were given, not newer ones.
        await UploadAsync("shirt_U_mine", mine);
        (await StoredPartsAsync("shirt_U_mine"))
            .Should()
            .Equal(("ch", 20_000), ("ls", 20_000), ("ch", 20_001));

        // And so is the hotel's copy of it, taken out and put back.
        await UploadAsync(
            "shirt_U_mine",
            Library("shirt_U_mine", ("ch", 20_000), ("ls", 20_000), ("ch", 20_001))
        );
        (await StoredPartsAsync("shirt_U_mine"))
            .Should()
            .Equal(("ch", 20_000), ("ls", 20_000), ("ch", 20_001));
        (await PartRowsAsync()).Should().HaveCount(5);

        // Taken away, the library leaves the map and keeps its rows, so it comes back the same.
        await _assets.DeleteAsync(AssetBundleKind.Figure, "shirt_U_mine", STAFF, Ct);
        (await MapAsync()).Should().NotContainKey("shirt_U_mine");
        await UploadAsync("shirt_U_mine", mine);
        (await MapAsync())["shirt_U_mine"]
            .Should()
            .BeEquivalentTo(["ch 20000", "ls 20000", "ch 20001"]);
    }

    [Fact]
    public async Task an_uploads_parts_keep_numbers_of_the_hotels_own_that_are_free()
    {
        // Habbo's SnowWar jackets have two numbers of the hotel's range.
        await HabboShipsAsync("jacket_U_snowwar", ("ch", 20_000), ("ch", 20_001));

        // 77 moves past Habbo's two and past 20002, which the file names itself.
        await UploadAsync("shirt_U_mine", Library("shirt_U_mine", ("ch", 77), ("ch", 20_002)));
        (await StoredPartsAsync("shirt_U_mine")).Should().Equal(("ch", 20_003), ("ch", 20_002));

        // Another hotel's file with the same numbers is another shirt.
        await UploadAsync("shirt_U_other", Library("shirt_U_other", ("ch", 20_002)));
        (await StoredPartsAsync("shirt_U_other")).Should().Equal(("ch", 20_004));
        (await StoredPartsAsync("jacket_U_snowwar")).Should().Equal(("ch", 20_000), ("ch", 20_001));
    }

    [Fact]
    public async Task an_upload_draws_the_part_a_piece_of_the_hotels_own_named_before_it()
    {
        await _figures.ImportAsync(Version(1, string.Empty), STAFF, Ct);
        await _figures.SaveAsync(
            FigureRecordKind.Set,
            """{"id":20000,"type":"ch","gender":"U","club":0,"colorable":false,"selectable":true,"preselectable":false,"sellable":false,"parts":[{"id":900,"type":"ch","colorable":false,"index":0,"colorindex":0}],"hiddenlayers":[]}""",
            STAFF,
            Ct
        );

        await UploadAsync("shirt_U_mine", Library("shirt_U_mine", ("ch", 900)));

        (await StoredPartsAsync("shirt_U_mine")).Should().Equal(("ch", 900));
        (await MapAsync())["shirt_U_mine"].Should().Equal("ch 900");
    }

    [Fact]
    public async Task habbos_piece_and_part_whose_numbers_the_hotel_took_get_the_next_free_ones_everywhere()
    {
        await _figures.ImportAsync(Version(1, string.Empty), STAFF, Ct);

        // The hotel draws a shirt of its own as part 20900 and makes it piece 20900.
        await UploadAsync("shirt_U_mine", Library("shirt_U_mine", ("ch", 20900)));
        await _figures.SaveAsync(
            FigureRecordKind.Set,
            """{"id":20900,"type":"ch","gender":"U","club":0,"colorable":false,"selectable":true,"preselectable":false,"sellable":false,"parts":[{"id":20900,"type":"ch","colorable":false,"index":0,"colorindex":0}],"hiddenlayers":[]}""",
            STAFF,
            Ct
        );

        var mine = await SetAsync(20900);

        // Habbo's next release has a piece 20900 drawn from a part 20900 of its own.
        await _figures.ImportAsync(Version(2, HABBOS_20900), STAFF, Ct);

        // The hotel's piece is as it was; Habbo's is piece 20901, and its part is 20901 too.
        (await SetAsync(20900))!.ToJsonString().Should().Be(mine!.ToJsonString());

        var theirs = await SetAsync(20901);

        theirs!["gender"]!.GetValue<string>().Should().Be("F");
        theirs["parts"]![0]!["id"]!.GetValue<int>().Should().Be(20901);

        // Habbo's library comes with its pictures named for 20900, and is stored named for 20901.
        var kept = await HabboShipsAsync("shirt_U_habbo", ("ch", 20900));

        FigureLibraryParts.Read(kept, "shirt_U_habbo").Should().Equal(("ch", 20901));
        (await StoredPartsAsync("shirt_U_habbo")).Should().Equal(("ch", 20901));
        (await StoredPartsAsync("shirt_U_mine")).Should().Equal(("ch", 20900));

        var map = await MapAsync();

        map["shirt_U_habbo"].Should().Equal("ch 20901");
        map["shirt_U_mine"].Should().Equal("ch 20900");

        // The client is sent Habbo's piece under the hotel's numbers.
        var sent = await FileAsync(GamedataFiles.FIGURE_DATA);

        sent.Should().Contain("\"id\":20901");
        JsonNode.Parse(sent)!["setTypes"]!.AsArray().Single()!["sets"]!
            .AsArray()
            .Select(x => x!["id"]!.GetValue<int>())
            .Should()
            .BeEquivalentTo([210, 20900, 20901]);

        // The next release changes Habbo's piece: its own row follows, by Habbo's number.
        await _figures.ImportAsync(
            Version(3, HABBOS_20900.Replace("club=\"2\"", "club=\"0\"", StringComparison.Ordinal)),
            STAFF,
            Ct
        );
        (await SetAsync(20900))!.ToJsonString().Should().Be(mine.ToJsonString());
        (await SetAsync(20901))!["club"]!.GetValue<int>().Should().Be(0);
        (await SetAsync(20902)).Should().BeNull();

        // Staff replace Habbo's library with a redrawn copy of Habbo's file: its numbers are
        // read as Habbo's, so it is the same part.
        await UploadAsync("shirt_U_habbo", Library("shirt_U_habbo", ("ch", 20900)));
        (await StoredPartsAsync("shirt_U_habbo")).Should().Equal(("ch", 20901));
        (await MapAsync())["shirt_U_habbo"].Should().Equal("ch 20901");
    }

    [Fact]
    public async Task a_part_that_moves_never_takes_a_number_the_same_release_names()
    {
        await _figures.ImportAsync(Version(1, string.Empty), STAFF, Ct);
        await UploadAsync("shirt_U_mine", Library("shirt_U_mine", ("ch", 20900)));

        // Habbo ships parts 20900 and 20901 together: 20900 moves, and must not push 20901 along.
        await _figures.ImportAsync(
            Version(
                2,
                """<set id="20900" gender="F" club="0" colorable="0" selectable="1" preselectable="0"><part id="20900" type="ch" colorable="0" index="0" colorindex="0"/></set><set id="20901" gender="F" club="0" colorable="0" selectable="1" preselectable="0"><part id="20901" type="ch" colorable="0" index="0" colorindex="0"/></set>"""
            ),
            STAFF,
            Ct
        );

        (await SetAsync(20900))!["parts"]![0]!["id"]!.GetValue<int>().Should().Be(20902);
        (await SetAsync(20901))!["parts"]![0]!["id"]!.GetValue<int>().Should().Be(20901);
    }

    [Fact]
    public async Task a_library_uploaded_before_parts_were_rows_draws_what_its_file_holds_and_no_other_library_does()
    {
        // As the hotel is after the move to rows: Habbo's part under its library, and an upload
        // with a file and no parts.
        _db.Insert(
            new FigurePartEntity
            {
                Type = "ch",
                Number = 77,
                Library = "shirt_U_habbo",
                FileId = 77,
                HabboId = 77,
                Listed = true,
            }
        );
        Bundle(
            "shirt_U_habbo",
            AssetBundleSource.Habbo,
            await StoreAsync("shirt_U_habbo", ("ch", 77))
        );

        var old = Library("shirt_U_old", ("ch", 77), ("ch", 500));

        Bundle(
            "shirt_U_old",
            AssetBundleSource.Upload,
            await _folder.Store.WriteAsync(AssetBundleKind.Figure, "shirt_U_old", old, Ct)
        );
        (await MapAsync())["shirt_U_old"].Should().BeEmpty();

        await _folder.FigureLibraries.AdoptAsync(Ct);

        // Its file can't be renamed now, so the part Habbo's library draws stays Habbo's.
        var map = await MapAsync();

        map["shirt_U_old"].Should().Equal("ch 500");
        map["shirt_U_habbo"].Should().Equal("ch 77");
        (
            await File.ReadAllBytesAsync(
                _folder.Store.FullPathOf(AssetBundleKind.Figure, "shirt_U_old"),
                Ct
            )
        )
            .Should()
            .Equal(old);
    }

    /// <summary>Habbo's figure map lists a library and its file is taken in, as a sync does both.</summary>
    private async Task<NitroBundle> HabboShipsAsync(
        string name,
        params (string Type, int Number)[] parts
    )
    {
        await _folder.FigureLibraries.ListHabboAsync([(name, parts)], Ct);

        var kept = await _folder.FigureLibraries.KeepHabboAsync(name, Library(name, parts), Ct);

        Bundle(
            name,
            AssetBundleSource.Habbo,
            await _folder.Store.WriteAsync(AssetBundleKind.Figure, name, kept, Ct)
        );

        return NitroBundle.Read(kept);
    }

    private Task<string> StoreAsync(string name, params (string Type, int Number)[] parts) =>
        _folder.Store.WriteAsync(AssetBundleKind.Figure, name, Library(name, parts), Ct);

    private void Bundle(string name, AssetBundleSource source, string hash) =>
        _db.Insert(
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

    private Task UploadAsync(string name, byte[] library) =>
        _assets.UploadAsync(AssetBundleKind.Figure, null, $"{name}.nitro", library, STAFF, Ct);

    /// <summary>A clothing library that draws these parts, one picture each, with a sheet.</summary>
    private static byte[] Library(string name, params (string Type, int Number)[] parts)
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

    /// <summary>The parts the stored library's pictures and its sheet's frames are named for.</summary>
    private async Task<List<(string Type, int Number)>> StoredPartsAsync(string name)
    {
        var bundle = NitroBundle.Read(
            await File.ReadAllBytesAsync(_folder.Store.FullPathOf(AssetBundleKind.Figure, name), Ct)
        );
        var parts = FigureLibraryParts.Read(bundle, name);

        // The sheet's frames are renamed with the pictures that draw them.
        JsonNode.Parse(bundle.Files[$"{name}_spritesheet.json"])!["frames"]!
            .AsObject()
            .Select(x => x.Key)
            .Should()
            .Equal(parts.Select(x => $"{name}_h_std_{x.Type}_{x.Number}_0_0"));

        return parts;
    }

    /// <summary>The figure map the client is sent: each library's parts, as "type number".</summary>
    private async Task<Dictionary<string, List<string>>> MapAsync() =>
        JsonNode.Parse(await FileAsync(GamedataFiles.FIGURE_MAP))!["libraries"]!
            .AsArray()
            .ToDictionary(
                x => x!["id"]!.GetValue<string>(),
                x =>
                    x!["parts"]!
                        .AsArray()
                        .Select(p => $"{p!["type"]!.GetValue<string>()} {p["id"]!.GetValue<int>()}")
                        .ToList()
            );

    private async Task<string> FileAsync(string file) =>
        Encoding.UTF8.GetString(
            GamedataBytes.Decompress((await _files.GetCurrentAsync(file, Ct)).Gzipped)
        );

    private async Task<JsonObject?> SetAsync(int id)
    {
        await using var dbCtx = await _db.CreateDbContextAsync(Ct);
        var key = id.ToString(System.Globalization.CultureInfo.InvariantCulture);

        return (await FigureRows.FindAsync(dbCtx, FigureRecordKind.Set, [key], Ct))
            .GetValueOrDefault(key)
            ?.Record;
    }

    private async Task<List<FigurePartEntity>> PartRowsAsync()
    {
        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        return await dbCtx.FigureParts.AsNoTracking().ToListAsync(Ct);
    }

    /// <summary>A version of Habbo's figure data with these pieces among its shirts.</summary>
    private int Version(int id, string sets)
    {
        var data = Encoding.UTF8.GetBytes(
            FIGURE_DATA.Replace("SET", sets, StringComparison.Ordinal)
        );

        _db.Insert(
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
