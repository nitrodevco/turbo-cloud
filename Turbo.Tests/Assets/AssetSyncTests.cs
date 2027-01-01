using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Assets.Conversion;
using Turbo.Assets.Nitro;
using Turbo.Database.Entities.Achievements;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Entities.Guilds;
using Turbo.Database.Entities.Hotel;
using Turbo.Database.Entities.Quests;
using Turbo.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Files;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Habbo;
using Turbo.Gamedata.Habbo.Client;
using Turbo.Gamedata.Plugins;
using Turbo.Habbo;
using Turbo.Habbo.Client;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;
using Turbo.Tests.Catalog;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Assets;

/// <summary>
/// A sync from Habbo: what Habbo lists is downloaded and converted into the bundle folder with a
/// row each; the next sync skips what is up to date and what failed in a way that won't pass, and
/// tries again what may; an upload is never replaced. A Habbo check starts one only when that is
/// on and no job runs.
/// </summary>
public sealed class AssetSyncTests : IAsyncDisposable
{
    private const string VARIABLES = "https://www.habbo.com/gamedata/external_variables/0";
    private const string FURNIDATA = "https://www.habbo.com/gamedata/furnidata_json/0";
    private const string TEXTS = "https://www.habbo.com/gamedata/external_flash_texts/0";
    private const string FURNI = "https://images.habbo.com/dcr/hof_furni";
    private const string GORDON = "https://images.habbo.com/gordon/flash-assets-PRODUCTION-1";

    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly HabboHost _habbo = new();
    private readonly AssetFolder _folder;
    private readonly AssetJobs _jobs;
    private readonly AssetSyncService _sync;
    private readonly List<AssetDiscoveryCatalog> _catalogs = [];

    public AssetSyncTests()
        : this(new AssetBundleConfig { DownloadConcurrency = 3, ConvertConcurrency = 2 }) { }

    private AssetSyncTests(AssetBundleConfig config)
    {
        _folder = new AssetFolder(_db, config);
        _fakes.Handlers["CreateClient"] = _ => new HttpClient(_habbo, disposeHandler: false);
        _jobs = new AssetJobs(
            Options.Create(config),
            _fakes.Create<IHostApplicationLifetime>(),
            TimeProvider.System,
            NullLogger<IAssetJobs>.Instance
        );
        _sync = Sync(config);

        _habbo.Serve(
            VARIABLES,
            $"flash.client.url=//images.habbo.com/gordon/flash-assets-PRODUCTION-1/\npet.configuration=dog,cat,dog\n"
        );
        _habbo.Serve(
            FURNIDATA,
            """
            {
              "roomitemtypes": { "furnitype": [
                { "classname": "chair", "revision": 5 },
                { "classname": "chair*2", "revision": 7 },
                { "classname": "gone", "revision": 3 },
                { "classname": "kept", "revision": 9 },
                { "classname": "lamp", "revision": 2 },
                { "classname": "ads_cheetos", "revision": 4 },
                { "classname": "bad name", "revision": 1 }
              ] },
              "wallitemtypes": { "furnitype": [
                { "classname": "poster", "revision": 1 }
              ] }
            }
            """
        );
        _habbo.Serve($"{FURNI}/7/chair.swf", NitroConverterTests.Swf());
        _habbo.Serve($"{FURNI}/2/lamp.swf", "<html><body>Access denied</body></html>");
        _habbo.Serve($"{FURNI}/4/ads_cheetos.swf", NitroConverterTests.Swf());
        _habbo.Serve($"{FURNI}/4/ads_cheetos_camp.swf", NitroConverterTests.Swf());
        // Posters 5 and 12 have texts; only 5 has a file, as some of Habbo's don't.
        _habbo.Serve(
            TEXTS,
            "poster_5_name=Five\nposter_5_desc=The fifth\nposter_12_desc=Twelve\nposterize=no\n"
        );
        _habbo.Serve($"{FURNI}/1/poster5.swf", NitroConverterTests.Swf());
        _habbo.Serve($"{FURNI}/9/kept.swf", NitroConverterTests.Swf());
        _habbo.Serve(
            $"{GORDON}/effectmap.xml",
            """
            <map>
              <effect id="1" lib="Dance1" type="dance" revision="2"/>
              <effect id="5" lib="Dance1" type="fx" revision="3"/>
              <effect id="9" lib="fx_9" type="fx" revision="1"/>
            </map>
            """
        );
        _habbo.Serve(
            $"{GORDON}/figuremap.xml",
            """
            <map>
              <lib id="hh_human_body" revision="4"><part id="1" type="bd"/></lib>
              <lib id="shirt_U_gone" revision="2"><part id="9" type="ch"/></lib>
              <lib id="hh_pets" revision="1"/>
              <lib id="hh_human_fx" revision="1"/>
            </map>
            """
        );
        _habbo.Serve($"{GORDON}/hh_human_body.swf", NitroConverterTests.Swf());
        _habbo.Serve($"{GORDON}/hh_pets.swf", NitroConverterTests.Swf());
        _habbo.Serve($"{GORDON}/Dance1.swf", NitroConverterTests.Swf());
        _habbo.Serve($"{GORDON}/dog.swf", NitroConverterTests.Swf());
        _habbo.Serve($"{GORDON}/cat.swf", NitroConverterTests.Swf());

        // Staff uploaded their own "kept"; Habbo's must never replace it.
        _db.Insert(
            new AssetBundleEntity
            {
                Kind = AssetBundleKind.Furniture,
                Name = "kept",
                Source = AssetBundleSource.Upload,
                Hash = "own",
                Size = 3,
                UpdatedAt = DateTime.UtcNow,
            }
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        foreach (var catalog in _catalogs)
            await catalog.DisposeAsync();
        _folder.Dispose();
        _db.Dispose();
        _habbo.Dispose();
    }

    [Fact]
    public async Task A_sync_converts_what_Habbo_has_and_the_next_one_takes_only_what_may_pass_now()
    {
        // The image library pictures the client always shows, which this Habbo has none of.
        var library = (await _sync.PreviewAsync(relist: false, Ct))
            .Kinds.Single(x => x.Kind == AssetBundleKind.LibraryImage)
            .HabboLibraries;
        var first = await RunAsync();

        first.Status.Should().Be(AssetJobStatus.Done, first.Error);
        // The six room libraries and the catalog icon this Habbo lacks are among the failed, kept as
        // ones it has not.
        first
            .Result.Should()
            .Be($"8 converted, {12 + library} failed, 0 up to date, 1 uploads kept");
        first.Phase.Should().Be("Client libraries");

        var rows = await RowsAsync();

        // Furniture at the highest revision any of its colours has, kept as a bundle that reads.
        var chair = rows[(AssetBundleKind.Furniture, "chair")];
        chair.Revision.Should().Be("7");
        chair.Source.Should().Be(AssetBundleSource.Habbo);
        chair.Error.Should().BeNull();
        var chairFile = await File.ReadAllBytesAsync(
            Path.Combine(_folder.ContentRoot, "assets", "bundled", "furniture", "chair.nitro"),
            Ct
        );
        NitroBundle.Read(chairFile).Files.Keys.Should().Contain("test_box.json");
        chair.Hash.Should().Be(GamedataBytes.Hash(chairFile));
        chair.Size.Should().Be(chairFile.Length);

        // A 404 won't pass until the revision changes; a page from the filter may.
        rows[(AssetBundleKind.Furniture, "gone")]
            .Should()
            .Match<AssetBundleEntity>(x =>
                x.Error == "Habbo has no file at its address." && !x.Retry && x.Hash == null
            );
        rows[(AssetBundleKind.Furniture, "lamp")]
            .Should()
            .Match<AssetBundleEntity>(x => x.Error != null && x.Retry && x.Hash == null);

        // The one poster item has no file: each poster its texts name is a bundle of its own, at
        // the poster item's revision, as the client loads it.
        rows.Should().NotContainKey((AssetBundleKind.Furniture, "poster"));
        _habbo.Requests.Should().NotContain($"{FURNI}/1/poster.swf");
        rows[(AssetBundleKind.Furniture, "poster5")]
            .Should()
            .Match<AssetBundleEntity>(x => x.Revision == "1" && x.Hash != null);
        rows[(AssetBundleKind.Furniture, "poster12")]
            .Should()
            .Match<AssetBundleEntity>(x => x.Hash == null && !x.Retry);
        rows.Should().NotContainKey((AssetBundleKind.Furniture, "posterize"));

        // A campaign's version is taken under its own name, at its furniture's revision.
        rows[(AssetBundleKind.Furniture, "ads_cheetos_camp")]
            .Should()
            .Match<AssetBundleEntity>(x => x.Revision == "4" && x.Hash != null);
        rows.Should().NotContainKey((AssetBundleKind.Furniture, "bad name"));

        // Effects by library, each the one effect it is listed under first; pets by name, each
        // with the places Habbo's list has it at.
        rows[(AssetBundleKind.Effect, "Dance1")]
            .Should()
            .Match<AssetBundleEntity>(x => x.Revision == "3" && x.Hash != null);
        (await EffectsAsync()).Should().Equal((1, "Dance1", 1), (9, "fx_9", 9));
        File.Exists(Path.Combine(_folder.Store.Root, "bundled", "effects", "Dance1.nitro"))
            .Should()
            .BeTrue();
        rows[(AssetBundleKind.Effect, "fx_9")].Retry.Should().BeFalse();

        // Clothing by the figure map's libraries, but those drawn from elsewhere.
        rows[(AssetBundleKind.Figure, "hh_human_body")]
            .Should()
            .Match<AssetBundleEntity>(x => x.Revision == "4" && x.Hash != null);
        File.Exists(Path.Combine(_folder.Store.Root, "bundled", "figures", "hh_human_body.nitro"))
            .Should()
            .BeTrue();
        rows[(AssetBundleKind.Figure, "shirt_U_gone")].Error.Should().NotBeNull();
        rows.Should().NotContainKey((AssetBundleKind.Figure, "hh_pets"));
        rows.Should().NotContainKey((AssetBundleKind.Figure, "hh_human_fx"));
        _habbo.Requests.Should().NotContain($"{GORDON}/hh_pets.swf");
        rows[(AssetBundleKind.Pet, "dog")]
            .Should()
            .Match<AssetBundleEntity>(x => x.Revision == "PRODUCTION-1" && x.Hash != null);
        (await PetTypesAsync()).Should().Equal((0, "dog", 0), (1, "cat", 1), (2, "dog", 2));
        File.Exists(Path.Combine(_folder.Store.Root, "bundled", "pet", "cat.nitro"))
            .Should()
            .BeTrue();

        // The upload is as staff left it, and Habbo's file was never asked for.
        rows[(AssetBundleKind.Furniture, "kept")]
            .Should()
            .Match<AssetBundleEntity>(x =>
                x.Source == AssetBundleSource.Upload && x.Hash == "own" && x.Revision == null
            );
        _habbo.Requests.Should().NotContain($"{FURNI}/9/kept.swf");

        _habbo.ClearRequests();

        var second = await RunAsync();

        second
            .Result.Should()
            .Be($"0 converted, 1 failed, {19 + library} up to date, 1 uploads kept");
        _habbo
            .Requests.Where(x => x.EndsWith(".swf", StringComparison.Ordinal))
            .Should()
            .Equal($"{FURNI}/2/lamp.swf");
        (await RowsAsync())[(AssetBundleKind.Furniture, "chair")].Hash.Should().Be(chair.Hash);
    }

    [Fact]
    public async Task The_preview_lists_what_a_sync_would_take_without_downloading_any_of_it()
    {
        var before = await _sync.PreviewAsync(relist: false, Ct);

        _habbo.Requests.Should().NotContain(x => x.EndsWith(".swf", StringComparison.Ordinal));
        before.Revision.Should().Be("PRODUCTION-1");
        before
            .Kinds.Select(x => x.Kind)
            .Should()
            .Equal(
                AssetBundleKind.Furniture,
                AssetBundleKind.Figure,
                AssetBundleKind.Effect,
                AssetBundleKind.Pet,
                AssetBundleKind.Room,
                AssetBundleKind.Badge,
                AssetBundleKind.CatalogIcon,
                AssetBundleKind.CatalogImage,
                AssetBundleKind.LibraryImage,
                AssetBundleKind.Sound
            );
        // The preview asks Habbo for no numbered file: it lists what the last sync found.
        _habbo
            .Requests.Should()
            .NotContain(x =>
                x.Contains("icon_", StringComparison.Ordinal)
                || x.Contains("sound_machine", StringComparison.Ordinal)
            );
        before.Kinds.Should().OnlyContain(x => x.Listed && x.Updated == 0);
        // Everything the first sync goes on to try, and only that.
        // The six room libraries are new too, and the catalog icon the client's code names.
        before
            .Kinds.Where(x => x.Kind != AssetBundleKind.LibraryImage)
            .Sum(x => x.New)
            .Should()
            .Be(20);
        // And the image library pictures the client always shows.
        before
            .Kinds.Single(x => x.Kind == AssetBundleKind.LibraryImage)
            .Items.Select(x => x.Name)
            .Should()
            .Contain(FixedInLibrary);

        var furniture = before.Kinds[0];

        furniture.Uploads.Should().Be(1);
        furniture
            .Items.Select(x => x.Name)
            .Should()
            .Equal(
                "ads_cheetos",
                "ads_cheetos_camp",
                "chair",
                "gone",
                "lamp",
                "poster12",
                "poster5"
            );
        furniture
            .Items.Single(x => x.Name == "chair")
            .Should()
            .Match<AssetSyncPendingItem>(x =>
                x.Reason == AssetSyncReason.New && x.HabboRevision == "7" && x.HotelRevision == null
            );

        await RunAsync();
        _habbo.ClearRequests();

        // After it, only what may pass now: the library Habbo's filter refused.
        var after = await _sync.PreviewAsync(relist: false, Ct);

        _habbo.Requests.Should().BeEmpty("the sync read Habbo's lists just now");
        after
            .Kinds.Where(x => x.Kind != AssetBundleKind.LibraryImage)
            .Sum(x => x.UpToDate)
            .Should()
            .Be(19);
        after
            .Kinds.SelectMany(x => x.Items)
            .Should()
            .ContainSingle()
            .Which.Should()
            .Match<AssetSyncPendingItem>(x =>
                x.Name == "lamp"
                && x.Reason == AssetSyncReason.New
                && x.HotelRevision == "2"
                && x.Error != null
            );

        // A newer revision at Habbo shows once its lists are read again.
        _habbo.Serve(
            FURNIDATA,
            """{ "roomitemtypes": { "furnitype": [ { "classname": "chair", "revision": 8 } ] } }"""
        );

        (await _sync.PreviewAsync(relist: false, Ct)).Kinds[0].Updated.Should().Be(0);

        var relisted = (await _sync.PreviewAsync(relist: true, Ct)).Kinds[0];

        relisted.Updated.Should().Be(1);
        relisted
            .Items.Should()
            .ContainSingle(x => x.Reason == AssetSyncReason.Updated)
            .Which.Should()
            .Match<AssetSyncPendingItem>(x =>
                x.Name == "chair" && x.HotelRevision == "7" && x.HabboRevision == "8"
            );
    }

    [Fact]
    public async Task A_stale_preview_answers_at_once_and_reads_Habbo_again_behind_it()
    {
        var sync = Sync(new AssetBundleConfig { SyncPreviewMinutes = 0 });
        async Task<bool> ListsSofaAsync() =>
            (await sync.PreviewAsync(relist: false, Ct)).Kinds[0].Items.Any(x => x.Name == "sofa");

        (await ListsSofaAsync()).Should().BeFalse();

        _habbo.Serve(
            FURNIDATA,
            """{ "roomitemtypes": { "furnitype": [ { "classname": "sofa", "revision": 1 } ] } }"""
        );

        // The lists read before, though stale, answer without waiting on Habbo.
        (await ListsSofaAsync()).Should().BeFalse();

        var deadline = DateTime.UtcNow.AddSeconds(10);
        var relisted = false;

        while (!relisted && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20, Ct);
            relisted = await ListsSofaAsync();
        }

        relisted.Should().BeTrue();

        // The preview that saw it read Habbo again behind it too (the lists are always stale
        // here); the database closes after this test, and that read must be done by then.
        await _catalogs[^1].WhenRefreshedAsync(Ct);
    }

    [Fact]
    public async Task Asset_discovery_propagates_cancellation_from_a_remote_listing_request()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _habbo.Hold = hold.Task;
        using var stop = new CancellationTokenSource();

        var discovery = new AssetDiscoveryService(
            _db,
            Options.Create(new AssetBundleConfig()),
            Options.Create(new GamedataConfig()),
            new HabboGamedataClient(
                _fakes.Create<IHttpClientFactory>(),
                NullLogger<HabboGamedataClient>.Instance
            ),
            Client(),
            _folder.Store,
            TimeProvider.System,
            NullLogger<AssetDiscoveryService>.Instance
        );
        var listing = discovery.DiscoverAsync(_ => { }, probe: false, stop.Token);

        while (_habbo.Requests.Count == 0)
            await Task.Delay(1, Ct);

        await stop.CancelAsync();

        var canceled = false;

        try
        {
            await listing;
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }

        canceled.Should().BeTrue();
    }

    [Fact]
    public async Task The_room_libraries_badges_catalog_pictures_and_trax_samples_come_laid_out_as_nitro_studio_has_them()
    {
        const string IMAGES = "https://images.habbo.com/c_images";
        var gif = "GIF89a"u8.ToArray();

        await using (var dbCtx = await _db.CreateDbContextAsync(Ct))
        {
            dbCtx.CatalogPages.Add(
                new Turbo.Database.Entities.Catalog.CatalogPageEntity
                {
                    Id = 1,
                    Localization = "Front",
                    Icon = 1,
                    Layout = "frontpage",
                    SortOrder = 0,
                    Display = Turbo.Primitives.Catalog.Enums.CatalogPageDisplay.Regular,
                    ImageData = ["catalog_frontpage_headline", ""],
                }
            );
            await dbCtx.SaveChangesAsync(Ct);
        }

        _habbo.Serve($"{GORDON}/HabboRoomContent.swf", NitroConverterTests.Swf());
        // Texts name ACH_Test1 and a badge of their own; ACH_Test2 Habbo has but no text names.
        _habbo.Serve(
            TEXTS,
            "badge_name_ACH_Test1=Tester\nbadge_name_ACH_Test1_HHCA=Tester\nbadge_name_CA1_HHCA=Canada\nTEAM_badge_name=Team\nposter_5_name=Five\n"
        );
        _habbo.Serve($"{IMAGES}/album1584/ACH_Test1.gif", gif);
        // The Canadian hotel's badges, which the texts name too: never asked for, nor kept.
        _habbo.Serve($"{IMAGES}/album1584/ACH_Test1_HHCA.gif", gif);
        _habbo.Serve($"{IMAGES}/album1584/CA1_HHCA.gif", gif);
        _habbo.Serve($"{IMAGES}/album1584/ACH_Test2.gif", gif);
        _habbo.Serve($"{IMAGES}/album1584/TEAM.gif", gif);
        _habbo.Serve($"{IMAGES}/catalogue/icon_1.png", "png1");
        _habbo.Serve($"{IMAGES}/catalogue/icon_3.png", "png3");
        _habbo.Serve($"{IMAGES}/catalogue/catalog_frontpage_headline.gif", gif);
        _habbo.Serve(
            "https://images.habbo.com/dcr/hof_furni/mp3/sound_machine_sample_0.mp3",
            "mp3"
        );
        _habbo.Serve(
            FURNIDATA,
            """{ "roomitemtypes": { "furnitype": [] }, "wallitemtypes": { "furnitype": [] } }"""
        );

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);

        string[] files =
        [
            "bundled/room/HabboRoomContent.nitro",
            "c_images/album1584/ACH_Test1.gif",
            "c_images/album1584/ACH_Test2.gif",
            "c_images/album1584/TEAM.gif",
            "c_images/catalogue/icon_1.png",
            "c_images/catalogue/icon_3.png",
            "c_images/catalogue/catalog_frontpage_headline.gif",
            "sounds/sound_machine_sample_0.mp3",
        ];

        foreach (var file in files)
            File.Exists(Path.Combine(_folder.Store.Root, file)).Should().BeTrue(file);

        (
            await File.ReadAllBytesAsync(
                Path.Combine(_folder.Store.Root, "c_images/album1584/TEAM.gif"),
                Ct
            )
        )
            .Should()
            .Equal(gif);

        _habbo.Requests.Should().NotContain(x => x.Contains("_HHCA", StringComparison.Ordinal));

        var rows = await RowsAsync();

        rows.Keys.Should().NotContain(x => x.Item2.Contains("_HHCA", StringComparison.Ordinal));

        // A room library Habbo has not is kept as one it lacks, and not asked for again.
        rows[(AssetBundleKind.Room, "TileCursor")]
            .Should()
            .Match<AssetBundleEntity>(x => x.Hash == null && x.Error != null && !x.Retry);

        // What was found by asking is kept: the next sync asks above it, and takes nothing again.
        _habbo.ClearRequests();
        _habbo.Serve($"{IMAGES}/catalogue/icon_4.png", "png4");

        var again = await RunAsync();

        again.Status.Should().Be(AssetJobStatus.Done, again.Error);
        File.Exists(Path.Combine(_folder.Store.Root, "c_images/catalogue/icon_4.png"))
            .Should()
            .BeTrue();
        _habbo.Requests.Should().NotContain($"{IMAGES}/catalogue/icon_1.png");
        _habbo.Requests.Should().NotContain($"{IMAGES}/album1584/TEAM.gif");
    }

    [Fact]
    public async Task A_badge_its_texts_name_in_two_casings_is_kept_once_as_the_one_Habbo_serves()
    {
        // Habbo's texts name ACH_TetraBlokDailyWinner and ACH_TetrablokDailyWinner; its host,
        // which minds case, serves one, and the hotel's names are one row whatever their case.
        _habbo.Serve(
            TEXTS,
            "badge_name_ACH_TetraBlokWin=Win\nbadge_name_ACH_TetrablokWin=Win\nposter_5_name=Five\n"
        );
        _habbo.Serve(
            "https://images.habbo.com/c_images/album1584/ACH_TetrablokWin.gif",
            "GIF89a"u8.ToArray()
        );

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);

        var badges = (await RowsAsync()).Values.Where(x => x.Kind == AssetBundleKind.Badge);

        badges
            .Should()
            .ContainSingle()
            .Which.Should()
            .Match<AssetBundleEntity>(x => x.Name == "ACH_TetrablokWin.gif" && x.Hash != null);
    }

    [Fact]
    public async Task A_room_library_comes_from_habbos_html_client_and_is_taken_again_when_it_changes()
    {
        var hab = NitroConverterTests.Hab(
            ("TileCursor.json", "application/json", Encoding.UTF8.GetBytes(TileCursor)),
            ("TileCursor.png", "image/png", [1, 2, 3])
        );

        TestClientRelease.Serve(_habbo.Serve, ("local_include/TileCursor.hab", hab));
        await Client().CheckAsync(wait: true, Ct);

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);
        // Read from the release, not gordon; the others the client lacks still come from gordon.
        _habbo.Requests.Should().NotContain($"{GORDON}/TileCursor.swf");
        _habbo.Requests.Should().Contain($"{GORDON}/HabboRoomContent.swf");

        var tile = (await RowsAsync())[(AssetBundleKind.Room, "TileCursor")];

        tile.Revision.Should().Be(Convert.ToHexStringLower(SHA256.HashData(hab)));
        NitroBundle
            .Read(
                await File.ReadAllBytesAsync(
                    _folder.Store.FullPathOf(AssetBundleKind.Room, "TileCursor"),
                    Ct
                )
            )
            .Files["TileCursor.png"]
            .Should()
            .Equal(1, 2, 3);

        // Up to date while the release is the same.
        _habbo.ClearRequests();
        (await RunAsync()).Result.Should().StartWith("0 converted");
    }

    [Fact]
    public async Task The_avatar_and_variable_fx_libraries_are_built_from_habbos_html_client()
    {
        static (string, string, byte[]) Xml(string name, string xml) =>
            (name, "text/xml", Encoding.UTF8.GetBytes(xml));
        static (string, string, byte[]) Png(string name) =>
            (name, "image/png", new RgbaImage(2, 3, new byte[2 * 3 * 4]).EncodePng());

        var avatar = NitroConverterTests.Hab(
            Xml(
                "HabboAvatarGeometry",
                """<geometry direction="4"><camera><x>0</x><y>0</y><z>10</z></camera><avatarset id="full" main="1"><bodypart id="top"/></avatarset><type id="vertical"><bodypart id="top" x="0" y="0" z="0" radius="0.1"><item id="mco" x="0" y="0" z="0" radius="0.01" nx="0" ny="0" nz="-1" double="1"/></bodypart></type></geometry>"""
            ),
            Xml(
                "HabboAvatarPartSets",
                """<partSets><partSet><part set-type="ri" flipped-set-type="li"/></partSet><activePartSet id="figure"><activePart set-type="bd"/></activePartSet></partSets>"""
            ),
            Xml(
                "HabboAvatarFigure",
                """<figuredata><colors><palette id="1"><color id="99999" index="1" club="0" selectable="1">DDDDDD</color></palette></colors><sets><settype type="hd" paletteid="1" mand_m_0="1" mand_f_0="1" mand_m_1="0" mand_f_1="0"><set id="180" gender="U" club="0" colorable="1" selectable="1" preselectable="0" sellable="0"><part id="1" type="hd" colorable="1" index="0" colorindex="1"/></set></settype></sets></figuredata>"""
            ),
            Xml(
                "dance_sixseven_animation",
                """<animation name="dance.sixseven" desc="67"><frame><bodypart id="head" action="Default" frame="0" dx="0" dy="1" dd="0"/></frame></animation>"""
            ),
            Xml(
                "action_offset_lay",
                """<offsets><offset size="h" direction="4" x="-17" y="17" z="-0.9"/></offsets>"""
            ),
            Xml("action_offset_swim", "<offsets/>"),
            Xml(
                "HabboAvatarAnimation",
                """<animationSet><action id="Move"><part set-type="bd"><frame number="0" assetpartdefinition="wlk"/><frame number="1" assetpartdefinition="wlk" repeats="2"/></part></action></animationSet>"""
            ),
            Png("user_typing_png"),
            // A default figure's part, which the figure libraries carry.
            Png("h_std_bd_1_0_0")
        );
        var visualization = NitroConverterTests.Hab(
            Png("variablefx_icon_energy"),
            Png("pet_experience_bubble_png"),
            Xml(
                "variablefx_icon_metadata",
                """<icons><icon name="energy" x="2" y="-1" /><!-- <icon name="gone" x="0" y="0" /> --></icons>"""
            ),
            Xml(
                "variablefx_renderer_mapping",
                """<variableFxRenderers><renderer id="0" name="classic_progress" rendererClass="ClassicProgressBarRenderer" /></variableFxRenderers>"""
            )
        );

        TestClientRelease.Serve(
            _habbo.Serve,
            ($"generated/{ClientLibraries.AVATAR}.hab", avatar),
            ($"generated/{ClientLibraries.VISUALIZATION}.hab", visualization)
        );
        // Habbo's actions: one that effects 1 and 2 are not worn in, and the effects themselves.
        const string ACTIONS =
            """<?xml version="1.0"?><actions><!-- Main --><action id="Lay" state="lay" precedence="100" main="1" prevents="fx.1,fx.2"><type id="1" animated="true"/></action><action id="Wave" state="wave" animation="1"><param id="default" value="1"/></action><action id="AvatarEffect" state="fx" precedence="1000"><type id="2" animated="true" prevents="wav"/><type id="20" preventheadturn="true"/></action><action id="CarryItem" state="cri" assetpartdefinition="crr"><param id="default" value="0"/><param id="2" value="2"/><param id="3" value="3"/></action></actions>""";

        _habbo.Serve($"{GORDON}/HabboAvatarActions.xml", ACTIONS);
        await Client().CheckAsync(wait: true, Ct);

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);

        var rows = await RowsAsync();
        IReadOnlyDictionary<string, byte[]> Files(string library) =>
            NitroBundle
                .Read(
                    File.ReadAllBytes(_folder.Store.FullPathOf(AssetBundleKind.Template, library))
                )
                .Files;
        JsonNode Json(string library, string file) => JsonNode.Parse(Files(library)[file])!;

        rows[(AssetBundleKind.Template, ClientLibraries.AVATAR)]
            .Source.Should()
            .Be(AssetBundleSource.Built);

        // The renderer's tables, and the additions under the names it asks for them by.
        var library = ClientLibraries.AVATAR;

        Json(library, $"{library}.json")["assets"]!
            .AsArray()
            .Select(x => x!["name"]!.GetValue<string>())
            .Should()
            .Equal("avatar_addition_user_typing");
        Json(library, $"{library}_spritesheet.json")["frames"]!["avatar_addition_user_typing"]![
            "frame"
        ]!["w"]!
            .GetValue<int>()
            .Should()
            .Be(2);
        Json(library, "geometry.json")["types"]![0]!["bodyParts"]![0]!["items"]![0]!["double"]!
            .GetValue<bool>()
            .Should()
            .BeTrue();
        Json(library, "part-sets.json")["partSet"]![0]!["flippedSetType"]!
            .GetValue<string>()
            .Should()
            .Be("li");
        Json(library, "figure-data.json")["setTypes"]![0]!["sets"]![0]!["id"]!
            .GetValue<int>()
            .Should()
            .Be(180);
        Json(library, "built-in-animations.json")[0]!["name"]!
            .GetValue<string>()
            .Should()
            .Be("dance.sixseven");
        Json(library, "action-offsets.json")[0]!["offsets"]![0]!["z"]!
            .GetValue<double>()
            .Should()
            .Be(-0.9);
        Json(library, "action-offsets.json")[1]!["action"]!.GetValue<string>().Should().Be("swim");
        Json(library, "animations.json")[0]!["parts"]![0]!["frames"]![1]!["repeats"]!
            .GetValue<int>()
            .Should()
            .Be(2);

        // Habbo's actions, without which an avatar only stands.
        var actions = Json(library, "actions.json")["actions"]!;

        actions[0]!
            .ToJsonString()
            .Should()
            .Be(
                """{"id":"Lay","state":"lay","precedence":100,"main":true,"prevents":["fx.1","fx.2"],"types":[{"id":1,"animated":true}]}"""
            );
        actions[1]!["params"]![0]!["value"]!.GetValue<string>().Should().Be("1");

        // The library's bitmaps, the Variable FX's by their own names, and the tables those are drawn by.
        library = ClientLibraries.VISUALIZATION;
        Json(library, $"{library}.json")["assets"]!
            .AsArray()
            .Select(x => x!["name"]!.GetValue<string>())
            .Should()
            .Equal(
                "habbo-room-object-visualization-lib-pet_experience_bubble",
                "variablefx_icon_energy"
            );
        Json(library, ClientLibraries.VARIABLE_FX_TABLES)
            .ToJsonString()
            .Should()
            .Be(
                """{"icons":{"energy":{"x":2,"y":-1}},"renderers":[{"id":0,"name":"classic_progress","rendererClass":"ClassicProgressBarRenderer"}]}"""
            );

        // Built once while the release and the actions are the same; kept when the actions can't be read.
        var built = rows[(AssetBundleKind.Template, ClientLibraries.AVATAR)].UpdatedAt;

        _habbo.Serve($"{GORDON}/HabboAvatarActions.xml", "<html>filtered</html>");
        (await RunAsync()).Status.Should().Be(AssetJobStatus.Done);

        (await RowsAsync())[(AssetBundleKind.Template, ClientLibraries.AVATAR)]
            .UpdatedAt.Should()
            .Be(built);
        Files(ClientLibraries.AVATAR).Should().ContainKey("actions.json");

        // The hotel gave Habbo's number 2 to an effect of its own, so Habbo's 2 is its 40, and it
        // drew a hand item of its own as part 2, so Habbo's is its 50: the library is built
        // again, with the table in the hotel's numbers.
        _db.Insert(
            new FigurePartEntity
            {
                Type = "ri",
                Number = 50,
                HabboId = 2,
                Library = "hh_human_item",
            }
        );
        _db.Insert(new AvatarEffectEntity { Id = 2, Library = "Mine" });
        _db.Insert(
            new AvatarEffectEntity
            {
                Id = 40,
                Library = "Theirs",
                HabboId = 2,
            }
        );
        _habbo.Serve($"{GORDON}/HabboAvatarActions.xml", ACTIONS);
        (await RunAsync()).Status.Should().Be(AssetJobStatus.Done);

        actions = Json(ClientLibraries.AVATAR, "actions.json")["actions"]!;
        actions[0]!["prevents"]!.ToJsonString().Should().Be("""["fx.1","fx.40"]""");
        // An action's own type 2 is no effect; the effect action's is.
        actions[0]!["types"]![0]!["id"]!.GetValue<int>().Should().Be(1);
        actions[2]!["types"]!
            .ToJsonString()
            .Should()
            .Be(
                """[{"id":40,"animated":true,"prevents":["wav"]},{"id":20,"preventHeadTurn":true}]"""
            );
        // Hand item 2 is drawn from the part the hotel knows as 50; a wave's param is no part.
        actions[3]!["params"]!
            .ToJsonString()
            .Should()
            .Be(
                """[{"id":"default","value":"0"},{"id":"2","value":"50"},{"id":"3","value":"3"}]"""
            );
        actions[1]!["params"]![0]!["value"]!.GetValue<string>().Should().Be("1");
    }

    [Fact]
    public async Task Every_library_of_the_client_gets_its_templates_and_bitmaps_built_from_habbos_html_client()
    {
        static (string, string, byte[]) Xml(string name, string xml) =>
            (name, "text/xml", Encoding.UTF8.GetBytes(xml));
        static (string, string, byte[]) Png(string name, int width) =>
            (name, "image/png", new RgbaImage(width, 2, new byte[width * 2 * 4]).EncodePng());

        var windowManager = NitroConverterTests.Hab(
            Xml(
                "habbo_element_description_xml",
                """<elements><window type="frame" style="0" window_layout="habbo_window_layout_frame_xml"/><window type="scrollable_itemlist_vertical" style="0" window_layout="habbo_window_layout_list_xml"/></elements>"""
            ),
            Xml(
                "habbo_window_layout_frame_xml",
                """<layout name="frame" width="100" height="80"><window><container width="100" height="80"><children><container name="content_area" x="6" y="30" width="88" height="44"/></children></container></window></layout>"""
            ),
            Xml(
                "habbo_window_layout_list_xml",
                """<layout name="list" width="40" height="40"><window><itemlist_vertical name="_ITEMLIST" width="30" height="40"/></window></layout>"""
            ),
            Png("frame_close_png", 3)
        );
        var toolbar = NitroConverterTests.Hab(
            Xml(
                "purse_xml",
                """<?xml version="1.0"?><!-- the purse --><layout name="purse" width="120" height="60"><window><frame name="purse_frame" caption="%24%7Bpurse.title%7D" params="1" color="0xff418db0" width="120" height="60"><variables><var key="margin_top" value="20" type="int"/></variables><params><param name="relative_horizontal_scale_strech"/></params><children><bitmap name="coin"><variables><var key="asset_uri" value="coin_icon"/></variables></bitmap><bitmap name="close"><variables><var key="asset_uri" value="frame_close"/></variables></bitmap><bitmap name="gone"><variables><var key="asset_uri" value="no_such_bitmap"/></variables></bitmap><scrollable_itemlist_vertical name="list" width="40" height="40"/></children></frame></window></layout>"""
            ),
            Xml(
                "broken_xml",
                """<layout name="broken"><window><container><params><param name="no_such_param"/></params></container></window></layout>"""
            ),
            Xml("not_a_layout_xml", "<manifest/>"),
            Png("coin_icon_png", 4),
            // Drawn by name by the client's views, though no layout names it.
            Png("loose_art_png", 5)
        );
        // A library with no layout has its bitmaps, one with neither has no bundle.
        var plain = NitroConverterTests.Hab(Png("art_png", 2));
        var texts = NitroConverterTests.Hab(
            ("common_configuration", "text/plain", Encoding.UTF8.GetBytes("a=b"))
        );

        TestClientRelease.Serve(
            _habbo.Serve,
            ("generated/habbo-window-manager-com.hab", windowManager),
            ("generated/habbo-toolbar-com.hab", toolbar),
            ("generated/habbo-plain-com.hab", plain),
            ("generated/habbo-configuration-com.hab", texts),
            // The room's own, which a sync takes as a room bundle.
            ("local_include/TileCursor.hab", plain)
        );
        await Client().CheckAsync(wait: true, Ct);

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);

        var rows = await RowsAsync();
        IReadOnlyDictionary<string, byte[]> Files(string library) =>
            NitroBundle
                .Read(
                    File.ReadAllBytes(_folder.Store.FullPathOf(AssetBundleKind.Template, library))
                )
                .Files;

        rows.Keys.Where(x => x.Item1 == AssetBundleKind.Template)
            .Select(x => x.Item2)
            .Should()
            .BeEquivalentTo("habbo-plain-com", "habbo-toolbar-com", "habbo-window-manager-com");
        rows[(AssetBundleKind.Template, "habbo-toolbar-com")]
            .Source.Should()
            .Be(AssetBundleSource.Built);

        var toolbarFiles = Files("habbo-toolbar-com");
        var templates = JsonNode.Parse(toolbarFiles["templates.json"])!;

        templates["library"]!.GetValue<string>().Should().Be("habbo-toolbar-com");
        templates["version"]!.GetValue<string>().Should().Be(TestClientRelease.VERSION);
        templates["templates"]!
            .AsObject()
            .Select(x => x.Key)
            .Should()
            .Equal("habbo-toolbar-com/purse_xml");

        var purse = templates["templates"]!["habbo-toolbar-com/purse_xml"]!;
        var frame = purse["elements"]![0]!;

        frame["caption"]!.GetValue<string>().Should().Be("${purse.title}");
        frame["color"]!.GetValue<uint>().Should().Be(0xff418db0);
        frame["params"]!
            .ToJsonString()
            .Should()
            .Be("""{"events":["input"],"scale":["stretch","fixed"]}""");
        // The frame's content area is its window layout's, the top under its own margin_top.
        frame["margins"]!.ToJsonString().Should().Be("[6,20,6,6]");

        var children = frame["children"]!.AsArray();

        // A bitmap is named after the library it is found in: its own, else the window manager's.
        children[0]!["vars"]!["asset_uri"]!
            .GetValue<string>()
            .Should()
            .Be("habbo-toolbar-com-coin_icon");
        children[1]!["vars"]!["asset_uri"]!
            .GetValue<string>()
            .Should()
            .Be("habbo-window-manager-com-frame_close");
        children[2]!["vars"]!["asset_uri"]!.GetValue<string>().Should().Be("no_such_bitmap");
        // The composite window carries the window layout it is built from.
        purse["skins"]!["scrollable_itemlist_vertical:0"]!["name"]!
            .GetValue<string>()
            .Should()
            .Be("list");

        toolbarFiles
            .Keys.Should()
            .BeEquivalentTo(
                "habbo-toolbar-com.json",
                "templates.json",
                "habbo-toolbar-com-coin_icon.png",
                "habbo-toolbar-com-loose_art.png"
            );
        Files("habbo-window-manager-com")
            .Should()
            .ContainKey("habbo-window-manager-com-frame_close.png");

        var plainFiles = Files("habbo-plain-com");

        plainFiles
            .Keys.Should()
            .BeEquivalentTo("habbo-plain-com.json", "templates.json", "habbo-plain-com-art.png");
        Encoding
            .UTF8.GetString(plainFiles["templates.json"])
            .Should()
            .Be(
                $$$"""{"library":"habbo-plain-com","version":"{{{TestClientRelease.VERSION}}}","templates":{}}"""
            );
        job.Log.Should()
            .Contain("Template problem: habbo-toolbar-com: no_such_bitmap")
            .And.Contain(x =>
                x.StartsWith(
                    "Template problem: habbo-toolbar-com: broken_xml (Unknown window parameter",
                    StringComparison.Ordinal
                )
            );

        // A release without the library takes its bundle away, once it is taken in.
        await Client().ForgetAsync(TestClientRelease.VERSION, Ct);
        TestClientRelease.Serve(
            _habbo.Serve,
            ("generated/habbo-window-manager-com.hab", windowManager)
        );
        await Client().CheckAsync(wait: true, Ct);
        _sync.StartClientBuild(PlayerId.Parse(1), force: false, takeTemplates: true);
        (await WaitAsync()).Status.Should().Be(AssetJobStatus.Done);

        (await RowsAsync())
            .Keys.Where(x => x.Item1 == AssetBundleKind.Template)
            .Select(x => x.Item2)
            .Should()
            .Equal("habbo-window-manager-com");
        File.Exists(_folder.Store.FullPathOf(AssetBundleKind.Template, "habbo-toolbar-com"))
            .Should()
            .BeFalse();
    }

    [Fact]
    public async Task Habbos_air_client_is_never_downloaded_the_templates_are_the_html_clients_own()
    {
        const string AIR = "https://images.habbo.com/habbo-clients/air/win/prod/34_x/HabboWin.zip";

        // Build 116's own window manager has the icon and the Progression menu names its list
        // (menu_items), so nothing is taken from the AIR client the clienturls still name.
        var windowManager = NitroConverterTests.Hab(
            (
                "notice_xml",
                "text/xml",
                Encoding.UTF8.GetBytes(
                    """<layout name="notice" width="20" height="20"><window><bitmap name="icon"><variables><var key="asset_uri" value="cursed_dragon_adoption_icon"/></variables></bitmap></window></layout>"""
                )
            ),
            (
                "cursed_dragon_adoption_icon_png",
                "image/png",
                new RgbaImage(13, 18, new byte[13 * 18 * 4]).EncodePng()
            )
        );

        TestClientRelease.Serve(
            _habbo.Serve,
            ("generated/habbo-window-manager-com.hab", windowManager)
        );
        _habbo.Serve(
            "https://sandbox.habbo.com/gamedata/clienturls",
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
                new Dictionary<string, string>
                {
                    ["html-windows-version"] = TestClientRelease.VERSION,
                    ["html-windows"] = TestClientRelease.LISTING,
                    ["flash-windows-version"] = "34",
                    ["flash-windows"] = AIR,
                }
            )
        );
        _habbo.Serve(AIR, "a HabboWin.zip");
        await Client().CheckAsync(wait: true, Ct);

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);
        File.Exists(
                _folder.Store.FullPathOf(AssetBundleKind.Template, ClientTemplates.WINDOW_MANAGER)
            )
            .Should()
            .BeTrue();

        // Built again too: the AIR client is never asked for, kept, or named in the build.
        await Builder()
            .BuildAsync(null, PlayerId.Parse(1), force: true, takeTemplates: false, _ => { }, Ct);

        _habbo.Requests.Should().NotContain(AIR);
        Directory
            .Exists(Path.Combine(_folder.Store.Root, ".habbo-client", "air"))
            .Should()
            .BeFalse();
        (await Builder().GetAsync(Ct)).Notes.Should().NotContain(x => x.Contains("AIR"));
        job.Log.Should().NotContain(x => x.Contains("AIR"));
    }

    [Fact]
    public async Task The_window_managers_bundle_carries_the_ui_theme_beside_its_bitmaps()
    {
        TestClientRelease.Serve(
            _habbo.Serve,
            ("generated/habbo-window-manager-com.hab", Gamedata.ClientThemeTests.WindowManagerHab())
        );
        await Client().CheckAsync(wait: true, Ct);

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);

        var files = NitroBundle
            .Read(
                await File.ReadAllBytesAsync(
                    _folder.Store.FullPathOf(AssetBundleKind.Template, "habbo-window-manager-com"),
                    Ct
                )
            )
            .Files;
        var assets = JsonNode.Parse(files["habbo-window-manager-com.json"])!["assets"]!
            .AsArray()
            .Select(x => x!["name"]!.GetValue<string>())
            .ToList();

        files
            .Should()
            .ContainKeys(
                "theme.png",
                "theme_spritesheet.json",
                "theme-variants.json",
                "templates.json"
            );
        // The library's own bitmaps, and the theme's sprites, each on the sheet under its name.
        assets.Should().Contain("habbo-window-manager-com-habbo_border");
        assets.Where(x => x.StartsWith("theme-", StringComparison.Ordinal)).Should().NotBeEmpty();

        var frames = JsonNode.Parse(files["theme_spritesheet.json"])!["frames"]!.AsObject();

        assets
            .Where(x => x.StartsWith("theme-", StringComparison.Ordinal))
            .Should()
            .OnlyContain(x => frames.ContainsKey(x));
        JsonNode.Parse(files["theme-variants.json"])!["variants"].Should().NotBeNull();
    }

    [Fact]
    public async Task Window_templates_a_release_changed_wait_until_they_are_taken_in()
    {
        static (string Path, byte[] Data) Windows(string library, string layout, int width) =>
            (
                $"generated/{library}.hab",
                NitroConverterTests.Hab(
                    (
                        $"{layout}_xml",
                        "text/xml",
                        Encoding.UTF8.GetBytes(
                            $"""<layout name="{layout}" width="{width}" height="20"><window></window></layout>"""
                        )
                    )
                )
            );

        string PathOf(string library) =>
            _folder.Store.FullPathOf(AssetBundleKind.Template, library);

        var windowManager = (
            "generated/habbo-window-manager-com.hab",
            Gamedata.ClientThemeTests.WindowManagerHab()
        );

        TestClientRelease.Serve(
            _habbo.Serve,
            windowManager,
            Windows("habbo-navigator-com", "navigator", 20),
            Windows("habbo-old-com", "old", 20)
        );
        await Client().CheckAsync(wait: true, Ct);

        // The first build takes the templates by itself: there is nothing to keep as it was.
        (await RunAsync()).Status.Should().Be(AssetJobStatus.Done);
        File.Exists(PathOf("habbo-old-com")).Should().BeTrue();
        (await Builder().PreviewTemplatesAsync(Ct)).Items.Should().BeEmpty();

        var navigator = await File.ReadAllBytesAsync(PathOf("habbo-navigator-com"), Ct);

        // Habbo's next release: a window changed, a library gone, a library new.
        await Client().ForgetAsync(TestClientRelease.VERSION, Ct);
        TestClientRelease.Serve(
            _habbo.Serve,
            windowManager,
            Windows("habbo-navigator-com", "navigator", 30),
            Windows("habbo-new-com", "new", 20)
        );
        await Client().CheckAsync(wait: true, Ct);

        void NothingTaken()
        {
            File.ReadAllBytes(PathOf("habbo-navigator-com")).Should().Equal(navigator);
            File.Exists(PathOf("habbo-new-com")).Should().BeFalse();
            File.Exists(PathOf("habbo-old-com")).Should().BeTrue();
        }

        // A sync builds what changed, and leaves the templates: they wait.
        var synced = await RunAsync();

        synced.Status.Should().Be(AssetJobStatus.Done, synced.Error);
        synced.Log.Should().Contain(x => x.Contains("left as they are until taken in"));
        NothingTaken();

        var preview = await Builder().PreviewTemplatesAsync(Ct);

        preview.Version.Should().Be(TestClientRelease.VERSION);
        preview.Environment.Should().Be("sandbox");
        preview
            .Items.Select(x => (x.Library, x.Change))
            .Should()
            .Equal(
                ("habbo-navigator-com", HabboClientTemplateChange.Update),
                ("habbo-new-com", HabboClientTemplateChange.Add),
                ("habbo-old-com", HabboClientTemplateChange.Remove)
            );

        // Build now builds what the hotel has again: it takes nothing new of Habbo's either.
        _sync.StartClientBuild(PlayerId.Parse(1), force: true, takeTemplates: false);
        (await WaitAsync()).Status.Should().Be(AssetJobStatus.Done);
        NothingTaken();

        // Taken in, they are built from the release.
        _sync.StartClientBuild(PlayerId.Parse(1), force: false, takeTemplates: true);

        var taken = await WaitAsync();

        taken.Status.Should().Be(AssetJobStatus.Done, taken.Error);
        (await File.ReadAllBytesAsync(PathOf("habbo-navigator-com"), Ct))
            .Should()
            .NotEqual(navigator);
        File.Exists(PathOf("habbo-new-com")).Should().BeTrue();
        File.Exists(PathOf("habbo-old-com")).Should().BeFalse();

        preview = await Builder().PreviewTemplatesAsync(Ct);
        preview.Items.Should().BeEmpty();
        preview.TakenVersion.Should().Be(TestClientRelease.VERSION);
    }

    [Fact]
    public async Task A_library_the_hotel_has_no_bundle_of_is_built_though_Habbo_changed_nothing()
    {
        const string BEFORE = "95_classic-js-5f1c0a2b9d3e";
        const string AFTER = "96_classic-js-69df354f4175";
        const string ART = "habbo-loader-ui";

        static (string Path, byte[] Data) Art(string library, int size) =>
            (
                $"generated/{library}.hab",
                NitroConverterTests.Hab(
                    (
                        "art_png",
                        "image/png",
                        new RgbaImage(size, size, new byte[size * size * 4]).EncodePng()
                    )
                )
            );

        // As a hotel is that built its templates before a library with no layout was packed.
        async Task WithoutTheArtAsync()
        {
            await using var db = await _db.CreateDbContextAsync(Ct);

            db.AssetBundles.RemoveRange(
                db.AssetBundles.Where(x => x.Kind == AssetBundleKind.Template && x.Name == ART)
            );

            foreach (
                var row in db.AssetBundles.Where(x =>
                    x.Kind == AssetBundleKind.Template && x.Revision!.StartsWith("templates:")
                )
            )
                row.Revision = $"templates:2:{row.Revision!.Split(':')[2]}";

            await db.SaveChangesAsync(Ct);
            File.Delete(_folder.Store.FullPathOf(AssetBundleKind.Template, ART));
        }

        var windowManager = (
            "generated/habbo-window-manager-com.hab",
            Gamedata.ClientThemeTests.WindowManagerHab()
        );

        TestClientRelease.Serve(
            _habbo.Serve,
            BEFORE,
            windowManager,
            Art(ART, 4),
            Art("habbo-room-content", 4)
        );
        await Client().CheckAsync(wait: true, Ct);
        (await RunAsync()).Status.Should().Be(AssetJobStatus.Done);

        // On the release its templates are from, nothing of Habbo's waits: the sync builds it.
        await WithoutTheArtAsync();
        (await RunAsync()).Status.Should().Be(AssetJobStatus.Done);
        (await RowsAsync()).Should().ContainKey((AssetBundleKind.Template, ART));

        // On a newer one it waits with what Habbo changed, listed though its own library is the same.
        await WithoutTheArtAsync();
        TestClientRelease.Serve(
            _habbo.Serve,
            AFTER,
            windowManager,
            Art(ART, 4),
            Art("habbo-room-content", 8)
        );
        await Client().CheckAsync(wait: true, Ct);
        (await Builder().PreviewTemplatesAsync(Ct))
            .Items.Select(x => (x.Library, x.Change))
            .Should()
            .Equal(
                (ART, HabboClientTemplateChange.Add),
                ("habbo-room-content", HabboClientTemplateChange.Update)
            );
        _sync.StartClientBuild(PlayerId.Parse(1), force: false, takeTemplates: true);
        (await WaitAsync()).Status.Should().Be(AssetJobStatus.Done);
        File.Exists(_folder.Store.FullPathOf(AssetBundleKind.Template, ART)).Should().BeTrue();
    }

    [Fact]
    public async Task Window_templates_waiting_say_what_taking_them_in_would_change()
    {
        const string BEFORE = "95_classic-js-5f1c0a2b9d3e";
        const string AFTER = "96_classic-js-69df354f4175";

        static byte[] Icon(int size) =>
            new RgbaImage(size, size, new byte[size * size * 4]).EncodePng();

        static (string Path, byte[] Data) Library(
            string library,
            int width,
            string caption,
            int icon,
            string other = ""
        ) =>
            (
                $"generated/{library}.hab",
                NitroConverterTests.Hab(
                    (
                        "window_xml",
                        "text/xml",
                        Encoding.UTF8.GetBytes(
                            $"""<layout name="window" width="{width}" height="20"><window><text name="title" x="1" y="2" width="10" height="10" caption="{caption}"/></window></layout>"""
                        )
                    ),
                    ("icon_png", "image/png", Icon(icon)),
                    ("notes", "text/plain", Encoding.UTF8.GetBytes(other))
                )
            );

        string PathOf(string library) =>
            _folder.Store.FullPathOf(AssetBundleKind.Template, library);

        var windowManager = (
            "generated/habbo-window-manager-com.hab",
            Gamedata.ClientThemeTests.WindowManagerHab()
        );

        TestClientRelease.Serve(
            _habbo.Serve,
            BEFORE,
            windowManager,
            Library("habbo-catalog-com", 20, "Shop", 8),
            Library("habbo-navigator-com", 20, "Rooms", 8),
            Library("habbo-old-com", 20, "Old", 8)
        );
        await Client().CheckAsync(wait: true, Ct);
        (await RunAsync()).Status.Should().Be(AssetJobStatus.Done);
        (await Builder().CompareTemplatesAsync(Ct)).Should().BeEmpty();

        // Habbo's next release: a window wider with another title and icon, a library changed in
        // what no template is made of, one gone, and one new.
        TestClientRelease.Serve(
            _habbo.Serve,
            AFTER,
            windowManager,
            Library("habbo-catalog-com", 30, "${catalog.title}", 16),
            Library("habbo-navigator-com", 20, "Rooms", 8, other: "changed"),
            Library("habbo-new-com", 20, "New", 8)
        );
        await Client().CheckAsync(wait: true, Ct);

        var current = await File.ReadAllBytesAsync(PathOf("habbo-catalog-com"), Ct);
        var compared = await Builder().CompareTemplatesAsync(Ct);

        compared
            .Select(x => (x.Library, x.Change, x.Result))
            .Should()
            .Equal(
                ("habbo-catalog-com", HabboClientTemplateChange.Update, AssetCompareResult.Changed),
                (
                    "habbo-navigator-com",
                    HabboClientTemplateChange.Update,
                    AssetCompareResult.StampOnly
                ),
                ("habbo-new-com", HabboClientTemplateChange.Add, AssetCompareResult.Changed),
                ("habbo-old-com", HabboClientTemplateChange.Remove, AssetCompareResult.Changed)
            );

        var catalog = compared[0];
        var window = catalog.Windows.Should().ContainSingle().Subject;

        (catalog.StampBefore, catalog.StampAfter).Should().Be((BEFORE, AFTER));
        (window.Id, window.Change)
            .Should()
            .Be(("habbo-catalog-com/window_xml", AssetDiffChange.Changed));
        window.Edits.Should().Equal(new AssetPropertyEdit("width", "20", "30"));
        window
            .ElementsChanged.Should()
            .ContainSingle()
            .Which.Should()
            .Match<AssetElementDiff>(x => x.Element == "title")
            .And.Subject.As<AssetElementDiff>()
            .Edits.Should()
            .Equal(new AssetPropertyEdit("caption", "Shop", "${catalog.title}"));
        window.TextKeysAdded.Should().Equal("catalog.title");
        catalog
            .Entries.Select(x => (x.Name, x.Change, x.PixelsBefore, x.PixelsAfter))
            .Should()
            .Equal(
                (
                    "habbo-catalog-com-icon.png",
                    AssetDiffChange.Changed,
                    new AssetPixelSize(8, 8),
                    new AssetPixelSize(16, 16)
                )
            );
        compared[2]
            .Windows.Select(x => (x.Id, x.Change))
            .Should()
            .Equal(("habbo-new-com/window_xml", AssetDiffChange.Added));
        compared[3]
            .Windows.Select(x => (x.Id, x.Change))
            .Should()
            .Equal(("habbo-old-com/window_xml", AssetDiffChange.Removed));

        // Both sides of an image it names, and nothing of a side that has none, or that is no image.
        Task<byte[]?> Image(string library, string entry, bool now) =>
            Builder().ReadTemplateImageAsync(library, entry, now, Ct);

        (await Image("habbo-catalog-com", "habbo-catalog-com-icon.png", true))
            .Should()
            .Equal(Icon(8));
        (await Image("habbo-catalog-com", "habbo-catalog-com-icon.png", false))
            .Should()
            .Equal(Icon(16));
        (await Image("habbo-new-com", "habbo-new-com-icon.png", true)).Should().BeNull();
        (await Image("habbo-old-com", "habbo-old-com-icon.png", false)).Should().BeNull();
        (await Image("habbo-catalog-com", "templates.json", false)).Should().BeNull();
        (await Image("../habbo-catalog-com", "habbo-catalog-com-icon.png", true)).Should().BeNull();

        // Comparing takes nothing in: they still wait, and the hotel's bundle is as it was.
        (await Builder().PreviewTemplatesAsync(Ct)).Items.Should().HaveCount(4);
        (await File.ReadAllBytesAsync(PathOf("habbo-catalog-com"), Ct)).Should().Equal(current);

        // A bundle of the hotel's that can't be read says so, and the others are still compared.
        File.Delete(PathOf("habbo-navigator-com"));
        compared = await Builder().CompareTemplatesAsync(Ct);
        compared[0].Result.Should().Be(AssetCompareResult.Changed);
        compared[1].Result.Should().Be(AssetCompareResult.Unreadable);
        compared[1].Problem.Should().StartWith("The hotel's bundle could not be read: ");

        // Taken in, the bundle is the one the comparison was against, and nothing waits.
        _sync.StartClientBuild(PlayerId.Parse(1), force: false, takeTemplates: true);
        (await WaitAsync()).Status.Should().Be(AssetJobStatus.Done);
        NitroBundle
            .Read(await File.ReadAllBytesAsync(PathOf("habbo-catalog-com"), Ct))
            .Files["habbo-catalog-com-icon.png"]
            .Should()
            .Equal(Icon(16));
        (await Builder().CompareTemplatesAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_clients_texts_are_bundled_and_build_now_builds_every_library_again()
    {
        static (string, string, byte[]) Text(string name, string text) =>
            (name, "text/plain", Encoding.UTF8.GetBytes(text));

        var localization = NitroConverterTests.Hab(
            Text("default_localizations", "# a comment\nhello=Hello\nbye = Bye\\nnow\nempty=\n"),
            Text("default_localizations_de", "hello=Hallo\n"),
            // There too, but Flash never loads it.
            Text("development_localizations", "debug=yes\n")
        );

        TestClientRelease.Serve(
            _habbo.Serve,
            ($"generated/{ClientLibraries.LOCALIZATION}.hab", localization),
            ("generated/habbo-window-manager-com.hab", Gamedata.ClientThemeTests.WindowManagerHab())
        );
        await Client().CheckAsync(wait: true, Ct);
        (await RunAsync()).Status.Should().Be(AssetJobStatus.Done);

        var files = NitroBundle
            .Read(
                await File.ReadAllBytesAsync(
                    _folder.Store.FullPathOf(
                        AssetBundleKind.Template,
                        ClientLibraries.LOCALIZATION
                    ),
                    Ct
                )
            )
            .Files;

        files
            .Keys.Should()
            .BeEquivalentTo("habbo-localization-com.json", "DefaultLocalizations_de.json");
        // The base texts with the language's over them; an empty one is not kept.
        Encoding
            .UTF8.GetString(files["DefaultLocalizations_de.json"])
            .Should()
            .Be("""{"hello":"Hallo","bye":"Bye\nnow"}""");

        // What was built, for the panel.
        var built = await Builder().GetAsync(Ct);

        built.Version.Should().Be(TestClientRelease.VERSION);
        built.BuiltAt.Should().NotBeNull();
        built
            .Libraries.Select(x => (x.Library, x.Kind))
            .Should()
            .Contain(("habbo-localization-com", "texts"))
            .And.Contain(("habbo-window-manager-com", "window-manager"));
        built
            .Notes.Should()
            .Contain(x => x.Contains("has no generated/habbo-avatar-render-lib.hab"));

        // Up to date, a sync builds nothing; Build now builds every one again.
        (await RunAsync())
            .Log.Should()
            .NotContain(x => x.StartsWith("Built habbo-localization-com"));
        _sync.StartClientBuild(PlayerId.Parse(1), force: true, takeTemplates: false);

        var job = await WaitAsync();

        job.Kind.Should().Be(AssetJobKind.ClientBuild);
        job.Status.Should().Be(AssetJobStatus.Done, job.Error);
        job.Log.Should().Contain(x => x.StartsWith("Built habbo-localization-com"));
    }

    [Fact]
    public async Task The_clients_own_sounds_are_bundled_as_the_library_has_them()
    {
        byte[] respect = [0x49, 0x44, 0x33, 1, 2, 3];
        byte[] cuckoo = [0xff, 0xfb, 4, 5];
        const string PATH = $"generated/{ClientLibraries.SOUNDS}.hab";

        TestClientRelease.Serve(
            _habbo.Serve,
            (
                PATH,
                NitroConverterTests.Hab(
                    ("sound_respect_received", "sound/mp3", respect),
                    ("FURNITURE_cuckoo_clock", "sound/mp3", cuckoo),
                    ("notes_xml", "text/xml", Encoding.UTF8.GetBytes("<notes/>"))
                )
            ),
            ("generated/habbo-window-manager-com.hab", Gamedata.ClientThemeTests.WindowManagerHab())
        );
        await Client().CheckAsync(wait: true, Ct);

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);

        // Only the sounds, by the names the client plays them by, and the data its loader reads.
        var files = NitroBundle
            .Read(
                await File.ReadAllBytesAsync(
                    _folder.Store.FullPathOf(AssetBundleKind.Template, ClientLibraries.SOUNDS),
                    Ct
                )
            )
            .Files;

        files
            .Keys.Should()
            .BeEquivalentTo(
                "habbo-sound-manager-flash10-com.json",
                "sound_respect_received.mp3",
                "FURNITURE_cuckoo_clock.mp3"
            );
        files["sound_respect_received.mp3"].Should().Equal(respect);
        files["FURNITURE_cuckoo_clock.mp3"].Should().Equal(cuckoo);
        Encoding
            .UTF8.GetString(files["habbo-sound-manager-flash10-com.json"])
            .Should()
            .Be("""{"type":"habbo-sound-manager-flash10-com","assets":[]}""");
        (await Builder().GetAsync(Ct))
            .Libraries.Select(x => (x.Library, x.Kind))
            .Should()
            .Contain(("habbo-sound-manager-flash10-com", "sounds"));

        // A release that leaves the library as it was builds nothing again.
        (await RunAsync())
            .Log.Should()
            .NotContain(x => x.StartsWith("Built habbo-sound-manager-flash10-com"));

        // One without a sound in it is said so, and the bundle players have is kept.
        await Client().ForgetAsync(TestClientRelease.VERSION, Ct);
        TestClientRelease.Serve(
            _habbo.Serve,
            (
                PATH,
                NitroConverterTests.Hab(
                    ("notes_xml", "text/xml", Encoding.UTF8.GetBytes("<notes/>"))
                )
            ),
            ("generated/habbo-window-manager-com.hab", Gamedata.ClientThemeTests.WindowManagerHab())
        );
        await Client().CheckAsync(wait: true, Ct);
        await RunAsync();
        (await Builder().GetAsync(Ct))
            .Notes.Should()
            .Contain(x => x.EndsWith("The sound library has no sounds."));
        File.Exists(_folder.Store.FullPathOf(AssetBundleKind.Template, ClientLibraries.SOUNDS))
            .Should()
            .BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_release_is_built_from_as_soon_as_it_downloads_when_that_is_on(bool on)
    {
        var localization = NitroConverterTests.Hab(
            ("default_localizations", "text/plain", Encoding.UTF8.GetBytes("hello=Hello\n")),
            ("default_localizations_en", "text/plain", Encoding.UTF8.GetBytes("bye=Bye\n"))
        );
        var client = Client();
        using var after = new ClientBuildAfterDownload(
            client,
            _sync,
            _jobs,
            Options.Create(new GamedataConfig { ClientBuildAfterDownload = on }),
            TimeProvider.System,
            NullLogger<ClientBuildAfterDownload>.Instance
        );

        await after.StartAsync(Ct);
        TestClientRelease.Serve(
            _habbo.Serve,
            ($"generated/{ClientLibraries.LOCALIZATION}.hab", localization)
        );
        await client.CheckAsync(wait: true, Ct);

        // The build starts in the background once the download is kept.
        var deadline = DateTime.UtcNow.AddSeconds(on ? 10 : 1);

        while (_jobs.Current is null && DateTime.UtcNow < deadline)
            await Task.Delay(10, Ct);

        if (on)
        {
            var job = await WaitAsync();

            job.Kind.Should().Be(AssetJobKind.ClientBuild);
            job.Status.Should().Be(AssetJobStatus.Done, job.Error);
            File.Exists(
                    _folder.Store.FullPathOf(AssetBundleKind.Template, ClientLibraries.LOCALIZATION)
                )
                .Should()
                .BeTrue();
        }
        else
            _jobs.Current.Should().BeNull();

        await after.StopAsync(Ct);
    }

    [Fact]
    public async Task The_figure_and_effect_maps_are_built_from_the_bundles_and_follow_them()
    {
        // Habbo's maps: a dance by its own id, a part listed twice, a library with no file.
        _habbo.Serve(
            $"{GORDON}/effectmap.xml",
            """<map><effect id="dance.1" lib="Dance1" type="dance" revision="2"/><effect id="5" lib="Dance1" type="fx" revision="3"/><effect id="9" lib="fx_9" type="fx" revision="1"/></map>"""
        );
        _habbo.Serve(
            $"{GORDON}/figuremap.xml",
            """<map><lib id="hh_human_body" revision="4"><part id="1" type="bd"/><part id="1" type="lh"/></lib><lib id="hh_human_body" revision="4"><part id="1" type="bd"/></lib><lib id="shirt_U_gone" revision="2"><part id="9" type="ch"/></lib></map>"""
        );
        (await RunAsync()).Status.Should().Be(AssetJobStatus.Done);

        var files = new GamedataFileService(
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

        async Task<string> MapAsync(string file) =>
            Encoding.UTF8.GetString(
                GamedataBytes.Decompress((await files.GetCurrentAsync(file, Ct)).Gzipped)
            );

        // Only the bundles the hotel has: a clothing library's parts and a numbered effect from
        // their rows, a dance as Habbo's map lists it.
        (await MapAsync(GamedataFiles.FIGURE_MAP))
            .Should()
            .Be(
                """{"libraries":[{"id":"hh_human_body","revision":4,"parts":[{"id":1,"type":"bd"},{"id":1,"type":"lh"}]}]}"""
            );
        (await MapAsync(GamedataFiles.EFFECT_MAP))
            .Should()
            .Be(
                """{"effects":[{"id":"5","lib":"Dance1","type":"fx","revision":3},{"id":"dance.1","lib":"Dance1","type":"dance","revision":3}]}"""
            );

        // A clothing library of the hotel's own, which no map lists: the parts its file holds, in
        // numbers of the hotel's own.
        var assets = new AssetBundleService(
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
        var shirt = NitroBundle
            .Create(
                new Dictionary<string, byte[]>
                {
                    ["shirt_U_mine.json"] = Encoding.UTF8.GetBytes(
                        """{"type":"shirt_U_mine","assets":[{"name":"h_std_ch_77_0_0"},{"name":"h_std_ls_77_0_0"},{"name":"sh_std_ch_77_2_0"},{"name":"h_std_ch_77_1_0"}]}"""
                    ),
                }
            )
            .Write();

        await assets.UploadAsync(
            AssetBundleKind.Figure,
            null,
            "shirt_U_mine.nitro",
            shirt,
            PlayerId.Parse(1),
            Ct
        );

        (await MapAsync(GamedataFiles.FIGURE_MAP))
            .Should()
            .Contain(
                """{"id":"shirt_U_mine","parts":[{"id":20000,"type":"ch"},{"id":20000,"type":"ls"}]}"""
            );

        // A bundle taken away leaves the map.
        await assets.DeleteAsync(AssetBundleKind.Figure, "shirt_U_mine", PlayerId.Parse(1), Ct);
        (await MapAsync(GamedataFiles.FIGURE_MAP)).Should().NotContain("shirt_U_mine");
    }

    private const string TileCursor = """
        {"name":"TileCursor","type":"tile_cursor","documentClass":"TileCursor","logicType":"tile_cursor",
         "assets":{"tile_cursor_64_a_0_0":{"x":1,"y":2}},
         "spritesheet":{"frames":{"TileCursor_tile_cursor_64_a_0_0":{"frame":{"x":0,"y":0,"w":1,"h":1}}},"meta":{"image":"old.png"}}}
        """;

    [Fact]
    public async Task A_bundle_whose_file_is_gone_is_downloaded_again()
    {
        await RunAsync();

        // Its row still says it was taken at Habbo's revision; the folder lost the file.
        var chair = _folder.Store.FullPathOf(AssetBundleKind.Furniture, "chair");

        File.Delete(chair);
        _habbo.ClearRequests();

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);
        _habbo.Requests.Should().Contain($"{FURNI}/7/chair.swf");
        File.Exists(chair).Should().BeTrue();
    }

    [Fact]
    public async Task A_newer_revision_is_taken_again_and_a_library_stays_the_effect_it_was()
    {
        await RunAsync();

        _habbo.Serve(
            FURNIDATA,
            """{ "roomitemtypes": { "furnitype": [ { "classname": "chair", "revision": 8 } ] } }"""
        );
        _habbo.Serve($"{FURNI}/8/chair.swf", NitroConverterTests.Swf(twoAlike: true));
        _habbo.Serve(
            $"{GORDON}/effectmap.xml",
            """<map><effect id="1" lib="Dance1" revision="3"/><effect id="6" lib="Dance1" revision="3"/></map>"""
        );
        _habbo.ClearRequests();

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);
        _habbo.Requests.Should().Contain($"{FURNI}/8/chair.swf");
        _habbo.Requests.Should().NotContain($"{GORDON}/Dance1.swf");

        var rows = await RowsAsync();

        rows[(AssetBundleKind.Furniture, "chair")].Revision.Should().Be("8");
        // Habbo lists the library under a second number: it is the one effect it was, and an
        // effect Habbo no longer lists keeps its number too.
        (await EffectsAsync()).Should().Equal((1, "Dance1", 1), (9, "fx_9", 9));
    }

    [Fact]
    public async Task A_library_Habbo_lists_for_another_type_in_the_same_release_is_that_type_too()
    {
        await RunAsync();

        _habbo.Serve(
            VARIABLES,
            $"flash.client.url=//images.habbo.com/gordon/flash-assets-PRODUCTION-1/\npet.configuration=dog,cat,dog,cat\n"
        );
        _habbo.ClearRequests();

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);
        _habbo.Requests.Should().NotContain($"{GORDON}/cat.swf");
        (await PetTypesAsync())
            .Should()
            .Equal((0, "dog", 0), (1, "cat", 1), (2, "dog", 2), (3, "cat", 3));
    }

    [Fact]
    public async Task The_pads_of_stickies_are_taken_from_post_its_file_at_its_revision_as_the_client_loads_them()
    {
        // Habbo's furnidata keeps the old post.it items at revision 0, beside post_it: the client
        // loads both as post_it at the higher revision, and Habbo has no post.it.swf.
        _habbo.Serve(
            FURNIDATA,
            """
            { "roomitemtypes": { "furnitype": [] }, "wallitemtypes": { "furnitype": [
              { "classname": "post.it", "revision": 0 },
              { "classname": "post.it.vd", "revision": 0 },
              { "classname": "post_it_vd", "revision": 4 },
              { "classname": "post_it", "revision": 6 }
            ] } }
            """
        );
        _habbo.Serve($"{FURNI}/6/post_it.swf", NitroConverterTests.Swf());
        _habbo.Serve($"{FURNI}/4/post_it_vd.swf", NitroConverterTests.Swf());

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);
        _habbo.Requests.Should().NotContain(x => x.Contains("/post.it", StringComparison.Ordinal));

        var rows = await RowsAsync();

        rows[(AssetBundleKind.Furniture, "post_it")]
            .Should()
            .Match<AssetBundleEntity>(x => x.Revision == "6" && x.Hash != null && x.Error == null);
        rows[(AssetBundleKind.Furniture, "post_it_vd")]
            .Should()
            .Match<AssetBundleEntity>(x => x.Revision == "4" && x.Hash != null && x.Error == null);
        rows.Keys.Should().NotContain(x => x.Item2.StartsWith("post.it", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_check_starts_a_sync_only_when_that_is_on_and_no_job_runs()
    {
        var off = new AssetBundleConfig { SyncAfterCheck = false };

        Sync(off).StartAfterCheck(PlayerId.Parse(1)).Should().BeNull();
        _jobs.Current.Should().BeNull();
        _habbo.Requests.Should().BeEmpty();

        var hold = new TaskCompletionSource();
        _habbo.Hold = hold.Task;

        var started = _sync.StartAfterCheck(PlayerId.Parse(1));

        started.Should().NotBeNull();
        started!.Kind.Should().Be(AssetJobKind.Sync);
        _sync.StartAfterCheck(PlayerId.Parse(1)).Should().BeNull();
        _jobs.Current!.Id.Should().Be(started.Id);

        hold.SetResult();
        await WaitAsync();
    }

    [Fact]
    public async Task Catalog_pictures_by_name_take_in_only_those_the_hotel_lacks()
    {
        const string CATALOGUE = "https://images.habbo.com/c_images/catalogue";
        var gif = "GIF89a"u8.ToArray();

        _habbo.Serve($"{CATALOGUE}/had_it.gif", gif);
        _habbo.Serve($"{CATALOGUE}/spromo_spooky.gif", gif);
        _sync.StartCatalogPictures(PlayerId.Parse(1), ["had_it"]);
        (await WaitAsync()).Status.Should().Be(AssetJobStatus.Done);
        _habbo.ClearRequests();

        // Named as a page names them: without the .gif the client asks for, and once over.
        _sync.StartCatalogPictures(PlayerId.Parse(1), ["spromo_spooky", "had_it", " ", "had_it"]);

        var job = await WaitAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);
        File.Exists(Path.Combine(_folder.Store.Root, "c_images/catalogue/spromo_spooky.gif"))
            .Should()
            .BeTrue();
        _habbo.Requests.Should().Equal($"{CATALOGUE}/spromo_spooky.gif");
        (await RowsAsync())[(AssetBundleKind.CatalogImage, "spromo_spooky.gif")]
            .Source.Should()
            .Be(AssetBundleSource.Habbo, "a publish sends it, and a sync keeps it up to date");
    }

    [Fact]
    public async Task Image_library_pictures_are_taken_in_by_their_path_under_it()
    {
        const string LIBRARY = "https://images.habbo.com/c_images";
        var png = (byte[])[0x89, .. "PNG"u8];

        _habbo.Serve($"{LIBRARY}/web_promo_small/winter.png", png);
        _habbo.Serve($"{LIBRARY}/reception/sky.png", png);
        _sync.StartLibraryPictures(PlayerId.Parse(1), ["reception/sky.png"]);
        (await WaitAsync()).Status.Should().Be(AssetJobStatus.Done);
        _habbo.ClearRequests();

        _sync.StartLibraryPictures(
            PlayerId.Parse(1),
            ["web_promo_small/winter.png", "reception/sky.png", "../../appsettings.json", " "]
        );

        var job = await WaitAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);
        _habbo.Requests.Should().Equal($"{LIBRARY}/web_promo_small/winter.png");
        (
            await File.ReadAllBytesAsync(
                Path.Combine(_folder.Store.Root, "c_images/web_promo_small/winter.png"),
                Ct
            )
        )
            .Should()
            .Equal(png);
        (await RowsAsync())[(AssetBundleKind.LibraryImage, "web_promo_small/winter.png")]
            .Source.Should()
            .Be(AssetBundleSource.Habbo, "a publish sends it");
    }

    [Fact]
    public async Task A_sync_takes_every_picture_the_client_shows_from_the_image_library()
    {
        const string LIBRARY = "https://images.habbo.com/c_images";
        var png = (byte[])[0x89, .. "PNG"u8];

        await using (var dbCtx = await _db.CreateDbContextAsync(Ct))
        {
            GamedataVariableEntity Variable(string key, string value) =>
                new() { Key = key, Value = JsonSerializer.Serialize(value) };

            dbCtx.GamedataVariables.AddRange(
                // Habbo's snow: a moving object of no background set's, under the library itself.
                Variable(
                    "landing.view.bgobject.1",
                    "xmas2012/snowflake_size_1;randomwalk;50;-20;0;50;10;30;500"
                ),
                Variable(
                    "landing.view.background_left.uri",
                    "${image.library.url}reception/background_left_xmas26.png"
                ),
                Variable("landing.view.dynamic.slot.2.widget", "widgetcontainer"),
                Variable("landing.view.dynamic.slot.2.conf", "2020-01-01 00:00,shown"),
                Variable(
                    "landing.view.shown.layout",
                    "bitmap.uri,${image.library.url}web_promo_small/shown.png;bitmap.x,50"
                ),
                // Its elements: the client puts an image's path and a badge under the library itself.
                Variable(
                    "landing.view.shown.conf",
                    "image,web_promo_small/shown_image.png,20;rewardbadge,XMAS26"
                ),
                // A promo no schedule shows: the client is not sent it, and its picture is not taken.
                Variable(
                    "landing.view.over.layout",
                    "bitmap.uri,${image.library.url}web_promo_small/over.png;bitmap.x,50"
                ),
                // A notification's picture, written with a / too many as Habbo writes it.
                Variable(
                    "notification.reward_received",
                    """{"display":"BUBBLE","image":"${image.library.url}/notifications/reward_1.png"}"""
                ),
                // A badge's picture, which the badges keep, and a PNG beside them, which the library does.
                Variable(
                    "notification.npc.gift.received",
                    """{"image":"${image.library.url}album1584/X1517.gif"}"""
                ),
                Variable(
                    "notification.content_moderation.message_blocked",
                    """{"image":"${image.library.url}album1584/NO2.png"}"""
                ),
                // One with no picture of its own: the client draws its type's.
                Variable("notification.cfh.created", """{"display":"BUBBLE"}"""),
                Variable(
                    "targeted.offer.override.preview_image.65",
                    "targetedoffers/ufo_var_v1.png"
                )
            );
            dbCtx.PromoArticles.Add(
                new PromoArticleEntity
                {
                    Title = "News",
                    BodyText = "",
                    ButtonText = "",
                    LinkContent = "",
                    ImageUrl = "web_promo_small/article.png",
                }
            );
            dbCtx.CommunityGoals.Add(
                new CommunityGoalEntity
                {
                    Code = "xmas26",
                    LevelScores = "",
                    RewardRanks = "",
                }
            );
            dbCtx.CatalogPages.Add(
                new CatalogPageEntity
                {
                    Id = 1,
                    Name = "xmas_shop",
                    Localization = "Christmas",
                    Icon = 1,
                    Layout = "default_3x3",
                    SortOrder = 0,
                    Display = Turbo.Primitives.Catalog.Enums.CatalogPageDisplay.Regular,
                }
            );
            dbCtx.CatalogPageExpiries.Add(
                new CatalogPageExpiryEntity
                {
                    CatalogPageEntityId = 1,
                    ExpiresAt = DateTime.UtcNow.AddDays(1),
                    Image = "",
                }
            );
            dbCtx.CatalogFeaturedItems.Add(
                new CatalogFeaturedItemEntity
                {
                    Position = 1,
                    Title = "Christmas",
                    Image = "catalogue/feature_xmas26.png",
                    Type = Turbo.Primitives.Catalog.Enums.CatalogFrontPageItemType.Page,
                    Value = "xmas_shop",
                }
            );
            await dbCtx.SaveChangesAsync(Ct);
        }

        // A window the hotel's templates draw names its picture under the library.
        await _folder.Store.WriteAsync(
            AssetBundleKind.Template,
            "habbo-catalog-com",
            NitroBundle
                .Create(
                    new Dictionary<string, byte[]>
                    {
                        ["habbo-catalog-com.json"] =
                            """{"layouts":{"layout_bc":"<bitmap asset=\"${image.library.url}catalogue/bc_top.png\"/>"}}"""u8.ToArray(),
                    }
                )
                .Write(),
            Ct
        );

        string[] shown =
        [
            "album1584/NO2.png",
            "album1584/WIRD2.png",
            "album1584/XMAS26.png",
            "notifications/cfh_created.png",
            "notifications/reward_1.png",
            "reception/background_left_xmas26.png",
            "reception/catalog_teaser_xmas_shop.png",
            "reception/meter_level_0_xmas26.png",
            "reception/meter_level_1_xmas26.png",
            "reception/meter_level_2_xmas26.png",
            "reception/meter_level_3_xmas26.png",
            "reception/reception_backdrop_hotel_top_stretch.png",
            "reception/xmas26Reward.png",
            "targetedoffers/ufo_var_v1.png",
            "web_promo_small/article.png",
            "web_promo_small/shown.png",
            "web_promo_small/shown_image.png",
            "xmas2012/snowflake_size_1.png",
        ];

        // The library's catalogue is the catalog's pictures' folder, whatever names them.
        string[] catalogue = ["bc_top.png", "feature_xmas26.png"];

        foreach (var path in shown.Concat(catalogue.Select(x => $"catalogue/{x}")))
            _habbo.Serve($"{LIBRARY}/{path}", png);

        _habbo.Serve($"{LIBRARY}/album1584/X1517.gif", "GIF89a"u8.ToArray());
        _habbo.Serve($"{LIBRARY}/web_promo_small/over.png", png);

        var kinds = (await _sync.PreviewAsync(relist: true, Ct)).Kinds;
        var preview = kinds.Single(x => x.Kind == AssetBundleKind.LibraryImage);
        var listed = preview.Items.Select(x => x.Name).ToList();

        kinds
            .Single(x => x.Kind == AssetBundleKind.CatalogImage)
            .Items.Select(x => x.Name)
            .Should()
            .Equal(catalogue);

        preview.Truncated.Should().BeFalse();
        listed.Should().Contain(shown).And.Contain(FixedInLibrary);
        listed.Should().OnlyHaveUniqueItems().And.NotContain("web_promo_small/over.png");
        listed.Should().NotContain("notifications/reward_received.png", "its variable names one");

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);

        foreach (var path in shown.Concat(catalogue.Select(x => $"catalogue/{x}")))
            File.Exists(Path.Combine(_folder.Store.Root, "c_images", path)).Should().BeTrue(path);

        (await RowsAsync())[(AssetBundleKind.Badge, "X1517.gif")].Hash.Should().NotBeNull();
        _habbo.Requests.Should().NotContain($"{LIBRARY}/web_promo_small/over.png");
        _habbo.Requests.Should().Contain($"{LIBRARY}/newroom/model_a.png", "the client draws it");
        (await RowsAsync())[(AssetBundleKind.LibraryImage, "xmas2012/snowflake_size_1.png")]
            .Source.Should()
            .Be(AssetBundleSource.Habbo, "a publish sends it, for the hotel to host");
    }

    [Fact]
    public async Task A_sync_takes_the_pictures_the_client_names_after_what_the_hotel_has()
    {
        const string LIBRARY = "https://images.habbo.com/c_images";
        const string SHEETS = "https://images.habbo.com/habbicons/abc123";
        var png = (byte[])[0x89, .. "PNG"u8];

        _habbo.Serve(
            VARIABLES,
            "flash.client.url=//images.habbo.com/gordon/flash-assets-PRODUCTION-1/\npet.configuration=dog\nhabbicons.hash=abc123\n"
        );
        _db.Insert(
            new AchievementDefinitionEntity
            {
                AchievementId = 1,
                Revision = 1,
                DefinitionJson = """{"Category":"explore"}""",
            }
        );
        _db.Insert(new QuestCampaignEntity { Id = 1, Code = "spring" });
        _db.Insert(
            new QuestEntity
            {
                Id = 1,
                CampaignEntityId = 1,
                LocalizationCode = "WAVE",
                Type = "wave",
                ImageVersion = "2",
            }
        );
        // One of those the client prompts with in four frames.
        _db.Insert(
            new QuestEntity
            {
                Id = 2,
                CampaignEntityId = 1,
                LocalizationCode = "MOVEITEM",
                Type = "move",
            }
        );
        _db.Insert(
            new DailyTaskDefinitionEntity
            {
                Id = 1,
                Code = "chat",
                QuestType = "chat",
                ImageVersion = "_v2",
            }
        );
        _db.Insert(
            new GuildBadgePartEntity
            {
                Id = 1,
                PartType = GuildBadgePartType.Symbol,
                PartId = 1,
                FileName = "symbol_wings_part1.gif",
                MaskFileName = "symbol_wings_part2.gif",
            }
        );
        _db.Insert(
            new GamedataVariableEntity
            {
                Id = 1,
                Key = "notifications.new_feature.image.x",
                Value = "\"https://images.habbo.com/c_images/catalogue/icon_34.png\"",
            }
        );

        string[] library =
        [
            "Badgeparts/badgepart_symbol_wings_part1.png",
            "Badgeparts/badgepart_symbol_wings_part2.png",
            "Quests/ach_category_explore.png",
            "Quests/achicon_explore.png",
            "Quests/spring.png",
            "Quests/spring_moveitem_a.png",
            "Quests/spring_moveitem_d.png",
            "Quests/spring_wave2.png",
            "dailytasks/chat_v2.png",
            "nux/nux_room_10_round.png",
        ];

        foreach (var path in library)
            _habbo.Serve($"{LIBRARY}/{path}", png);

        string[] sheets =
        [
            "habbicons.json",
            "habbicons_spritesheet.png",
            "collection_icons_spritesheet.png",
        ];

        // Beside Habbo's library and not in it: the hotel keeps them in its own.
        foreach (var sheet in sheets)
            _habbo.Serve($"{SHEETS}/{sheet}", png);

        _habbo.Serve($"{LIBRARY}/catalogue/icon_34.png", png);

        var job = await RunAsync();

        job.Status.Should().Be(AssetJobStatus.Done, job.Error);

        var rows = await RowsAsync();

        foreach (var path in library.Concat(sheets.Select(x => $"habbicons/abc123/{x}")))
        {
            rows[(AssetBundleKind.LibraryImage, path)].Hash.Should().NotBeNull(path);
            File.Exists(Path.Combine(_folder.Store.Root, "c_images", path)).Should().BeTrue(path);
        }

        rows[(AssetBundleKind.CatalogIcon, "icon_34.png")]
            .Hash.Should()
            .NotBeNull("a variable names it by its full address at Habbo");
    }

    [Fact]
    public async Task A_sync_takes_the_pictures_of_the_wallpapers_floors_and_landscapes_for_sale()
    {
        using var catalog = new CatalogFixture();

        catalog.AddDefinition(20, "wallpaper", ProductType.Wall, x =>
            x.FurniCategory = FurnitureCategory.WallPaper
        );
        catalog.AddDefinition(21, "landscape", ProductType.Wall, x =>
            x.FurniCategory = FurnitureCategory.Landscape
        );

        foreach (
            var (id, definition, param) in new[]
            {
                (900, 20, "201"),
                (901, 21, "1.1"),
                (902, 10, "7"),
            }
        )
            catalog.Db.Insert(
                new CatalogProductEntity
                {
                    Id = id,
                    CatalogOfferEntityId = CatalogFixture.SOLD,
                    ProductType = ProductType.Wall,
                    FurnitureDefinitionEntityId = definition,
                    ExtraParam = param,
                    Quantity = 1,
                    Offer = null!,
                }
            );

        await using var dbCtx = await catalog.Db.CreateDbContextAsync(Ct);

        (
            await ClientGamePictures.ShownAsync(
                dbCtx,
                new Dictionary<string, string>(),
                habbiconsHash: null,
                Ct
            )
        )
            .Where(x => x.StartsWith("catalogue/", StringComparison.Ordinal))
            .Should()
            .BeEquivalentTo("catalogue/th_wall_201.png", "catalogue/th_landscape_1_1_001.png");
    }

    /// <summary>What the client's code names that the library keeps itself: an icon of its is the catalog's.</summary>
    private static IEnumerable<string> FixedInLibrary =>
        ClientLibraryPictures.FIXED.Where(x =>
            !x.StartsWith("catalogue/", StringComparison.Ordinal)
        );

    private AssetSyncService Sync(AssetBundleConfig config)
    {
        var catalog = new AssetDiscoveryCatalog(
            new AssetDiscoveryService(
                _db,
                Options.Create(config),
                Options.Create(new GamedataConfig()),
                new HabboGamedataClient(
                    _fakes.Create<IHttpClientFactory>(),
                    NullLogger<HabboGamedataClient>.Instance
                ),
                Client(),
                _folder.Store,
                TimeProvider.System,
                NullLogger<AssetDiscoveryService>.Instance
            ),
            Options.Create(config),
            TimeProvider.System,
            _fakes.Create<IHostApplicationLifetime>(),
            NullLogger<AssetDiscoveryCatalog>.Instance
        );
        _catalogs.Add(catalog);
        return new AssetSyncService(
            _db,
            Options.Create(config),
            Options.Create(new GamedataConfig()),
            new HabboGamedataClient(
                _fakes.Create<IHttpClientFactory>(),
                NullLogger<HabboGamedataClient>.Instance
            ),
            catalog,
            Builder(),
            _folder.Store,
            _folder.FigureLibraries,
            _folder.EffectLibraries,
            _folder.PetLibraries,
            _jobs,
            TimeProvider.System,
            NullLogger<IAssetSyncService>.Instance
        );
    }

    private ClientBundleBuilder Builder() =>
        new(
            _db,
            _folder.Store,
            Client(),
            _fakes.Create<IChatStyleService>(),
            TimeProvider.System,
            NullLogger<ClientBundleBuilder>.Instance
        );

    private HabboClientService Client() =>
        new(
            _fakes.Create<IHttpClientFactory>(),
            _folder.Store.ClientOptions(
                new TestOptionsMonitor<GamedataConfig>(new GamedataConfig())
            ),
            TimeProvider.System,
            NullLogger<HabboClientService>.Instance
        );

    private async Task<AssetJobSnapshot> RunAsync()
    {
        _sync.Start(PlayerId.Parse(1));

        return await WaitAsync();
    }

    private async Task<AssetJobSnapshot> WaitAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (_jobs.Running)
        {
            DateTime.UtcNow.Should().BeBefore(deadline, "the sync should have finished");
            await Task.Delay(10, Ct);
        }

        return _jobs.Current!;
    }

    /// <summary>The hotel's effects: each one's number, its library and Habbo's number for it.</summary>
    private async Task<List<(int Id, string Library, int? HabboId)>> EffectsAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return
        [
            .. (await db.AvatarEffects.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct)).Select(
                x => (x.Id, x.Library, x.HabboId)
            ),
        ];
    }

    /// <summary>The hotel's pet types: each one's place, its library and Habbo's place for it.</summary>
    private async Task<List<(int Id, string Library, int? HabboId)>> PetTypesAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return
        [
            .. (await db.PetTypes.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct)).Select(x =>
                (x.Id, x.Library, x.HabboId)
            ),
        ];
    }

    private async Task<Dictionary<(AssetBundleKind, string), AssetBundleEntity>> RowsAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        var rows = await db
            .AssetBundles.AsNoTracking()
            .ToDictionaryAsync(x => (x.Kind, x.Name), Ct);
        var entity = db.Model.FindEntityType(typeof(AssetBundleEntity))!;

        // SQLite keeps a string of any length; the hotel's MySQL refuses one longer than its column.
        foreach (var row in rows.Values)
        foreach (var property in entity.GetProperties())
            if (
                property.GetMaxLength() is { } max
                && property.PropertyInfo?.GetValue(row) is string text
            )
                text.Length.Should().BeLessThanOrEqualTo(max, $"{row.Name}'s {property.Name}");

        return rows;
    }

    /// <summary>Habbo's hosts: what it serves by address, 404 for the rest; each request recorded.</summary>
    private sealed class HabboHost : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, byte[]> _files = new();
        private readonly ConcurrentQueue<string> _requests = new();

        /// <summary>When set, every request waits for it.</summary>
        public Task? Hold { get; set; }

        public IReadOnlyList<string> Requests => [.. _requests];

        public void Serve(string url, string text) => Serve(url, Encoding.UTF8.GetBytes(text));

        public void Serve(string url, byte[] data) => _files[url] = data;

        public void ClearRequests() => _requests.Clear();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var url = request.RequestUri!.ToString();

            _requests.Enqueue(url);

            if (Hold is { } hold)
                await hold.WaitAsync(cancellationToken);

            return _files.TryGetValue(url, out var data)
                ? new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(data),
                }
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
