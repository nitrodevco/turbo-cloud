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
using Turbo.Gamedata.Effects;
using Turbo.Gamedata.Files;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Plugins;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// An effect's number is one row's: a library is the effect its file is drawn for, unless
/// another effect has that number, when it is stored renamed to the next free one. The effect
/// map and the effects the server will give are those rows whose library the hotel has.
/// </summary>
public sealed class EffectLibrariesTests : IDisposable
{
    private static readonly PlayerId STAFF = new(7);

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly AssetFolder _folder;
    private readonly GamedataFileService _files;
    private readonly AssetBundleService _assets;
    private int _bundleId = 1000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public EffectLibrariesTests()
    {
        _files = new GamedataFileService(
            _db,
            Options.Create(new GamedataConfig()),
            new FurnitureOfferCatalog(
                _fakes.Create<ICatalogSnapshotProvider<NormalCatalog>>(),
                _fakes.Create<ICatalogSnapshotProvider<BuildersClubCatalog>>()
            ),
            _fakes.Create<IServerSettings>(),
            TimeProvider.System,
            new LoadedPluginGamedata(),
            NullLogger<GamedataFileService>.Instance
        );
        _folder = new AssetFolder(_db, files: _files);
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
    }

    public void Dispose()
    {
        _folder.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task an_uploaded_effect_is_an_effect_the_hotel_has_and_the_map_lists_it()
    {
        var uploaded = await UploadAsync("MyGlow", EffectBundles.Effect("MyGlow", 500));

        uploaded.Ids.Should().Equal(500);
        (await MapAsync()).Should().Equal(("500", "MyGlow", "fx"));
        _folder.Effects.Has(500).Should().BeTrue();
        _folder.Effects.Has(501).Should().BeFalse();
        _folder.Effects.Ids.Should().Equal(500);

        // A dance is a library and no numbered effect: kept, and listed by nothing here.
        var dance = await UploadAsync("MyDance", EffectBundles.Dance("MyDance"));

        dance.Ids.Should().BeEmpty();
        (await EffectRowsAsync()).Should().Equal((500, "MyGlow", null));
    }

    [Fact]
    public async Task an_upload_drawn_under_one_of_habbos_numbers_takes_one_of_the_hotels_own_and_is_stored_renamed()
    {
        await HabboListsAsync((33, "Spotlight"), (34, "Hover"));
        await HabboShipsAsync("Spotlight", 33);
        await HabboShipsAsync("Hover", 34);

        // The hotel's own was drawn as 33 too.
        var mine = EffectBundles.Effect("MyGlow", 33);
        var uploaded = await UploadAsync("MyGlow", mine);

        uploaded.Ids.Should().Equal(500);
        (await StoredNumberAsync("MyGlow")).Should().Be(500);
        (await StoredNumberAsync("Spotlight")).Should().Be(33);
        (await MapAsync())
            .Should()
            .Equal(("33", "Spotlight", "fx"), ("34", "Hover", "fx"), ("500", "MyGlow", "fx"));

        // The same file again is the same effect: the number it was given, not a newer one.
        (await UploadAsync("MyGlow", mine)).Ids.Should().Equal(500);
        // And so is the hotel's copy of it, taken out and put back.
        (await UploadAsync("MyGlow", EffectBundles.Effect("MyGlow", 500))).Ids.Should().Equal(500);
        (await EffectRowsAsync()).Should().HaveCount(3);

        // One no effect has is Habbo's to give all the same: a later release may use it.
        (await UploadAsync("MyHalo", EffectBundles.Effect("MyHalo", 249))).Ids.Should().Equal(501);
    }

    [Fact]
    public async Task habbos_effect_whose_number_the_hotel_took_gets_the_next_free_one_everywhere()
    {
        // The hotel drew an effect of its own as 500, before Habbo had one.
        await UploadAsync("MyGlow", EffectBundles.Effect("MyGlow", 500));

        // Habbo's next map has a 500 of its own, a 501, and a 503 drawn from 500's pictures.
        await HabboListsAsync((500, "Sparkle"), (501, "Rain"), (503, "SparkleBlue"));

        // Sparkle gives way past Habbo's own numbers, so Rain keeps Habbo's.
        (await EffectRowsAsync())
            .Should()
            .Equal(
                (500, "MyGlow", null),
                (501, "Rain", 501),
                (502, "Sparkle", 500),
                (503, "SparkleBlue", 503)
            );

        // Habbo's libraries come named for Habbo's numbers, and are stored named for the hotel's.
        var rain = EffectBundles.Effect("Rain", 501);

        await HabboShipsAsync("Sparkle", 500);
        (await HabboShipsAsync("Rain", 501)).Should().Equal(rain);
        await HabboShipsAsync("SparkleBlue", EffectBundles.Borrowing("SparkleBlue", 503, 500));

        (await StoredNumberAsync("Sparkle")).Should().Be(502);
        (await StoredNumberAsync("MyGlow")).Should().Be(500);
        (await StoredAsync("SparkleBlue")).AssetData("SparkleBlue")!["animations"]![0]!["sprites"]![
            1
        ]!["member"]!
            .GetValue<string>()
            .Should()
            .Be("std_fx502_1");
        (await MapAsync())
            .Should()
            .Equal(
                ("500", "MyGlow", "fx"),
                ("501", "Rain", "fx"),
                ("502", "Sparkle", "fx"),
                ("503", "SparkleBlue", "fx")
            );
        _folder.Effects.Ids.Should().Equal(500, 501, 502, 503);

        // What Habbo's files say of its 500 is read as the hotel's 502.
        await using (var dbCtx = await _db.CreateDbContextAsync(Ct))
            (await HabboEffectNumbers.MovedAsync(dbCtx, Ct))
                .Should()
                .Equal(new Dictionary<int, int> { [500] = 502 });

        // The next sync finds each by Habbo's number, and moves nothing.
        await HabboListsAsync((500, "Sparkle"), (501, "Rain"), (503, "SparkleBlue"));
        (await EffectRowsAsync()).Should().HaveCount(4);
        (await EffectRowsAsync()).Should().Contain((502, "Sparkle", 500));

        // Staff replace Habbo's library with a redrawn copy of Habbo's file: its number is read
        // as Habbo's, so it is the same effect.
        (await UploadAsync("Sparkle", EffectBundles.Effect("Sparkle", 500)))
            .Ids.Should()
            .Equal(502);
        (await StoredNumberAsync("Sparkle")).Should().Be(502);
    }

    [Fact]
    public async Task a_removed_effect_leaves_the_map_and_comes_back_under_the_number_it_had()
    {
        await HabboListsAsync((33, "Spotlight"));
        await HabboShipsAsync("Spotlight", 33);
        await UploadAsync("MyGlow", EffectBundles.Effect("MyGlow", 33));

        await _assets.DeleteAsync(AssetBundleKind.Effect, "MyGlow", STAFF, Ct);

        // The hotel has it no more: the map does not list it, and the server gives it to nobody.
        (await MapAsync()).Should().Equal(("33", "Spotlight", "fx"));
        _folder.Effects.Has(500).Should().BeFalse();

        // Its number stays its own: a new effect does not take it, and it comes back under it.
        (await UploadAsync("Other", EffectBundles.Effect("Other", 500))).Ids.Should().Equal(501);
        (await UploadAsync("MyGlow", EffectBundles.Effect("MyGlow", 33))).Ids.Should().Equal(500);
        _folder.Effects.Has(500).Should().BeTrue();
    }

    [Fact]
    public async Task a_library_kept_before_effects_were_rows_is_the_effect_its_file_holds()
    {
        // As the hotel is after the move to rows: Habbo's effect with its row, and two uploads
        // with a file and no row, one of them drawn under Habbo's number.
        _db.Insert(
            new AvatarEffectEntity
            {
                Id = 33,
                Library = "Spotlight",
                HabboId = 33,
            }
        );
        Bundle("Spotlight", AssetBundleSource.Habbo, await StoreAsync("Spotlight", 33));
        Bundle("Old", AssetBundleSource.Upload, await StoreAsync("Old", 77));
        Bundle("Clash", AssetBundleSource.Upload, await StoreAsync("Clash", 33));

        // The server starts.
        await _folder.EffectLibraries.AdoptAsync(Ct);

        (await EffectRowsAsync())
            .Should()
            .Equal((33, "Spotlight", 33), (77, "Old", null), (500, "Clash", null));
        _folder.Effects.Ids.Should().Equal(33, 77, 500);

        // The one that could not have its number is stored named for the one it got, and its
        // bundle's row says what the file is now.
        (await StoredNumberAsync("Clash")).Should().Be(500);
        (await StoredNumberAsync("Old")).Should().Be(77);

        await using var dbCtx = await _db.CreateDbContextAsync(Ct);
        var clash = await dbCtx.AssetBundles.AsNoTracking().SingleAsync(x => x.Name == "Clash", Ct);

        clash
            .Hash.Should()
            .Be(
                GamedataBytes.Hash(
                    await File.ReadAllBytesAsync(
                        _folder.Store.FullPathOf(AssetBundleKind.Effect, "Clash"),
                        Ct
                    )
                )
            );
    }

    [Fact]
    public async Task an_effects_own_length_is_set_on_its_row_and_read_by_the_server()
    {
        await UploadAsync("MyGlow", EffectBundles.Effect("MyGlow", 500));

        _folder.Effects.DurationSecondsOf(500).Should().BeNull();
        (await _assets.SetEffectDurationAsync(500, 90, STAFF, Ct)).Should().BeTrue();

        _folder.Effects.DurationSecondsOf(500).Should().Be(90);
        (await _assets.GetAsync(AssetBundleKind.Effect, "MyGlow", Ct))!
            .EffectDurationSeconds.Should()
            .Be(90);

        // Nothing is the hotel's usual length again.
        (await _assets.SetEffectDurationAsync(500, null, STAFF, Ct)).Should().BeTrue();
        _folder.Effects.DurationSecondsOf(500).Should().BeNull();

        // No such effect, and a length the client can't divide by.
        (await _assets.SetEffectDurationAsync(501, 90, STAFF, Ct)).Should().BeFalse();

        var zero = () => _assets.SetEffectDurationAsync(500, 0, STAFF, Ct);

        await zero.Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>Habbo's effect map lists these effects, as a sync reads it before it takes their files.</summary>
    private Task HabboListsAsync(params (int Number, string Library)[] effects) =>
        _folder.EffectLibraries.ListHabboAsync(effects, Ct);

    /// <summary>Habbo's file for a library is taken in, drawn for Habbo's number, as a sync keeps it.</summary>
    private Task<byte[]> HabboShipsAsync(string name, int number) =>
        HabboShipsAsync(name, EffectBundles.Effect(name, number));

    private async Task<byte[]> HabboShipsAsync(string name, byte[] file)
    {
        var kept = await _folder.EffectLibraries.KeepHabboAsync(name, file, Ct);

        Bundle(
            name,
            AssetBundleSource.Habbo,
            await _folder.Store.WriteAsync(AssetBundleKind.Effect, name, kept, Ct)
        );
        await _folder.EffectLibraries.ChangedAsync(Ct);

        return kept;
    }

    private Task<string> StoreAsync(string name, int number) =>
        _folder.Store.WriteAsync(
            AssetBundleKind.Effect,
            name,
            EffectBundles.Effect(name, number),
            Ct
        );

    private void Bundle(string name, AssetBundleSource source, string hash) =>
        _db.Insert(
            new AssetBundleEntity
            {
                Id = ++_bundleId,
                Kind = AssetBundleKind.Effect,
                Name = name,
                Revision = "1",
                Source = source,
                Hash = hash,
                UpdatedAt = DateTime.UtcNow,
            }
        );

    private Task<AssetBundleSnapshot> UploadAsync(string name, byte[] library) =>
        _assets.UploadAsync(AssetBundleKind.Effect, null, $"{name}.nitro", library, STAFF, Ct);

    private async Task<NitroBundle> StoredAsync(string name) =>
        NitroBundle.Read(
            await File.ReadAllBytesAsync(_folder.Store.FullPathOf(AssetBundleKind.Effect, name), Ct)
        );

    /// <summary>The effect the stored library is drawn for, with its pictures named for it too.</summary>
    private async Task<int?> StoredNumberAsync(string name)
    {
        var bundle = await StoredAsync(name);
        var number = EffectLibraryNumbers.Read(bundle, name);

        JsonNode.Parse(bundle.Files[$"{name}_spritesheet.json"])!["frames"]!
            .AsObject()
            .Select(x => x.Key)
            .Should()
            .Equal($"{name}_h_std_fx{number}_1_0_0");

        return number;
    }

    /// <summary>The effect map the client is sent: each entry's id, library and type.</summary>
    private async Task<List<(string Id, string Library, string Type)>> MapAsync() =>
        [
            .. JsonNode.Parse(
                Encoding.UTF8.GetString(
                    GamedataBytes.Decompress(
                        (await _files.GetCurrentAsync(GamedataFiles.EFFECT_MAP, Ct)).Gzipped
                    )
                )
            )!["effects"]!
                .AsArray()
                .Select(x =>
                    (
                        x!["id"]!.GetValue<string>(),
                        x["lib"]!.GetValue<string>(),
                        x["type"]!.GetValue<string>()
                    )
                ),
        ];

    private async Task<List<(int Id, string Library, int? HabboId)>> EffectRowsAsync()
    {
        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        return
        [
            .. (await dbCtx.AvatarEffects.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct)).Select(
                x => (x.Id, x.Library, x.HabboId)
            ),
        ];
    }
}
