using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Achievements;
using Turbo.Achievements.Configuration;
using Turbo.Achievements.Content;
using Turbo.Admin.Assets;
using Turbo.Admin.Content.Sections;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Texts;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Packs.Enums.PackOutcome;

namespace Turbo.Tests.Packs;

/// <summary>
/// Files in a pack (<c>docs/packs.md</c>, <i>Pictures and sounds</i>): anything of the client's
/// image library, at its path there, and the client's sounds. Each is kept where the client asks
/// for it and recorded as an upload, and an achievement that waited for its badge's picture is
/// given once the hotel has it, whether the pack brought it or staff imported it.
/// </summary>
public sealed class AssetFileContentTests : IDisposable
{
    private const string PICTURES = "content/c_images/";
    private const string SOUNDS = "content/sounds/";
    private const string SAMPLE = "sound_machine_sample_90001.mp3";

    private const string ACHIEVEMENT = """
        [
          {
            "key": "walker", "category": "identity", "source": "identity.figure-change",
            "reducer": "Counter",
            "levels": [{ "requirement": 1, "badgeCode": "ACH_Walker1" }]
          }
        ]
        """;

    private static readonly byte[] Mp3 = [.. "ID3"u8, 4, 0, 0, 0, 0, 0, 0];

    /// <summary>A file of each kind the library has, by its path there.</summary>
    private static readonly (string Path, AssetBundleKind Kind, byte[] Data)[] Library =
    [
        ("album1584/PCK1.gif", AssetBundleKind.Badge, TestPictures.Gif("badge")),
        ("catalogue/icon_9001.png", AssetBundleKind.CatalogIcon, TestPictures.Png()),
        ("catalogue/pack_header.gif", AssetBundleKind.CatalogImage, TestPictures.Gif("header")),
        ("habbicons/pack.json", AssetBundleKind.LibraryImage, "{}"u8.ToArray()),
        ("pack/deep/picture.png", AssetBundleKind.LibraryImage, TestPictures.Png(32, 32)),
        ("Quests/pack_quest.png", AssetBundleKind.LibraryImage, TestPictures.Png(64, 64)),
    ];

    private readonly Hotel _hotel = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _hotel.Dispose();

    [Fact]
    public async Task A_pack_brings_any_file_of_the_image_library_and_sounds_and_another_hotel_gets_the_same()
    {
        var installed = await _hotel.Packs.InstallAsync(
            PackHarness.Zip(
                PackHarness.KEY,
                "1.0.0",
                [.. Library.Select(x => (PICTURES + x.Path, x.Data)), (SOUNDS + SAMPLE, Mp3)]
            )
        );

        Outcomes(installed, ImageContentSection.NAME)
            .Should()
            .BeEquivalentTo(Library.Select(x => (x.Path, Given)));
        Outcomes(installed, SoundContentSection.NAME).Should().Equal((SAMPLE, Given));

        foreach (var (path, _, data) in Library)
            _hotel.FileAt("c_images/" + path).Should().Equal(data, path);

        _hotel.FileAt("sounds/" + SAMPLE).Should().Equal(Mp3);

        // Uploads, so a sync from Habbo leaves them alone and a publish sends them.
        await using (var db = await _hotel.Db.CreateDbContextAsync(Ct))
        {
            var rows = await db.AssetBundles.AsNoTracking().ToListAsync(Ct);

            rows.Should().OnlyContain(x => x.Source == AssetBundleSource.Upload);
            rows.Select(x => x.Kind)
                .Should()
                .BeEquivalentTo([.. Library.Select(x => x.Kind), AssetBundleKind.Sound]);
        }

        var files = await _hotel.Packs.Installer.ExportAsync(
            [
                new ContentSelection(ImageContentSection.NAME, null),
                new ContentSelection(SoundContentSection.NAME, null),
            ],
            Ct
        );

        files
            .Keys.Should()
            .BeEquivalentTo([.. Library.Select(x => PICTURES + x.Path), SOUNDS + SAMPLE]);

        using var other = new Hotel();

        await other.Packs.InstallAsync(
            PackHarness.Zip("exported", "1.0.0", [.. files.Select(x => (x.Key, x.Value))])
        );

        foreach (var (path, _, data) in Library)
            other.FileAt("c_images/" + path).Should().Equal(data, path);
    }

    [Fact]
    public async Task A_file_the_client_could_not_use_is_refused_with_why_and_the_rest_are_given()
    {
        var installed = await _hotel.Packs.InstallAsync(
            PackHarness.Zip(
                PackHarness.KEY,
                "1.0.0",
                (PICTURES + "album1584/PCK1.gif", "no picture"u8.ToArray()),
                (PICTURES + "album1584/PCK2.gif", TestPictures.Png()),
                (PICTURES + "album1584/PCK3_HHCA.gif", TestPictures.Gif()),
                (PICTURES + "habbicons/pack.json", "{"u8.ToArray()),
                (PICTURES + "Quests/pack.png", TestPictures.Gif()),
                (SOUNDS + "song.mp3", Mp3),
                (SOUNDS + SAMPLE, "no sound"u8.ToArray())
            )
        );

        Reasons(installed, ImageContentSection.NAME)
            .Should()
            .BeEquivalentTo([
                ("album1584/PCK1.gif", "PCK1.gif is not a GIF or a PNG."),
                ("album1584/PCK3_HHCA.gif", "The hotel keeps no Canadian (_HHCA) badges."),
                ("habbicons/pack.json", "habbicons/pack.json is not JSON."),
                ("Quests/pack.png", "pack.png is a GIF: name it .gif."),
            ]);
        // The client asks for a badge as .gif, whichever of the two it is.
        Outcomes(installed, ImageContentSection.NAME)
            .Should()
            .Contain(("album1584/PCK2.gif", Given));
        Reasons(installed, SoundContentSection.NAME)
            .Should()
            .BeEquivalentTo([
                (
                    "song.mp3",
                    "song.mp3 is no sound the client asks for: name it sound_machine_sample_<number>.mp3."
                ),
                (SAMPLE, $"{SAMPLE} is not an MP3."),
            ]);
    }

    [Fact]
    public async Task An_achievement_and_its_badges_picture_come_in_one_pack()
    {
        var pack = PackHarness.Zip(
            PackHarness.KEY,
            "1.0.0",
            ("content/achievements.json", System.Text.Encoding.UTF8.GetBytes(ACHIEVEMENT)),
            (PICTURES + "album1584/ACH_Walker1.gif", TestPictures.Gif("walker"))
        );

        // The plan counts on the picture the same pack brings.
        var plan = await _hotel.Packs.PlanAsync(pack);

        Outcomes(plan, "achievements").Should().Equal(("walker", Given));
        (await _hotel.Achievements.StoredAsync(Ct)).Should().BeEmpty();

        var installed = await _hotel.Packs.InstallAsync(pack);

        Outcomes(installed, "achievements").Should().Equal(("walker", Given));
        (await _hotel.Achievements.StoredAsync(Ct)).Select(x => x.Key).Should().Equal("walker");
    }

    [Fact]
    public async Task An_achievement_that_waited_for_its_badges_picture_is_given_once_staff_import_it()
    {
        var installed = await _hotel.Packs.InstallAsync(
            PackHarness.Zip(PackHarness.KEY, "1.0.0", ("content/achievements.json", ACHIEVEMENT))
        );
        var waiting = installed.Report!.Sections.Single().Items.Single();

        waiting.Outcome.Should().Be(Waiting);
        waiting.Missing.Should().Equal(ContentNames.BadgePicture("ACH_Walker1"));

        // Another badge's picture is not what it waits for.
        await _hotel.ImportBadgeAsync("ACH_Talker1", Ct);
        (await _hotel.Achievements.StoredAsync(Ct)).Should().BeEmpty();

        await _hotel.ImportBadgeAsync("ACH_Walker1", Ct);
        (await _hotel.Achievements.StoredAsync(Ct)).Select(x => x.Key).Should().Equal("walker");
        (await _hotel.Packs.LedgerAsync()).Should().Equal(("walker", Given));
    }

    /// <summary>The catalog's pictures are changed with the catalog's node, as on its own page; any other with the gamedata's.</summary>
    [Fact]
    public async Task What_a_pack_of_pictures_needs_goes_by_which_pictures_it_brings()
    {
        const string CATALOG = "catalogue/pack_header.gif";
        const string BADGE = "album1584/PCK1.gif";

        (await NeedsAsync(CATALOG)).Should().Equal(PermissionNodes.Catalog.MANAGE);
        (await NeedsAsync(BADGE)).Should().Equal(PermissionNodes.Gamedata.MANAGE);
        (await NeedsAsync(CATALOG, BADGE))
            .Should()
            .BeEquivalentTo([PermissionNodes.Catalog.MANAGE, PermissionNodes.Gamedata.MANAGE]);

        async Task<string[]> NeedsAsync(params string[] paths)
        {
            string[]? needs = null;
            using var upload = new MemoryStream(
                PackHarness.Zip(
                    PackHarness.KEY,
                    "1.0.0",
                    [.. paths.Select(x => (PICTURES + x, TestPictures.Gif()))]
                )
            );

            await _hotel.Packs.Packs.PlanAsync(
                upload,
                pack =>
                {
                    needs = [.. pack.Needs.Select(x => x.Node)];

                    return null;
                },
                new PackInstallOptions(PackHarness.STAFF),
                Ct
            );

            return needs!;
        }
    }

    private static PackSectionReport SectionOf(PackResult result, string name) =>
        result.Report!.Sections.Single(x => x.Section == name);

    private static (string Key, PackOutcome Outcome)[] Outcomes(
        PackResult result,
        string section
    ) => [.. SectionOf(result, section).Items.Select(x => (x.Key, x.Outcome))];

    /// <summary>The items the section refused, each with why.</summary>
    private static (string Key, string? Reason)[] Reasons(PackResult result, string section) =>
        [
            .. SectionOf(result, section)
                .Items.Where(x => x.Outcome == Refused)
                .Select(x => (x.Key, x.Reason)),
        ];

    /// <summary>A hotel with an asset folder, whose packs bring files and achievements.</summary>
    private sealed class Hotel : IDisposable
    {
        private readonly AssetFolder _assets;
        private readonly AssetFiles _files;
        private readonly Lazy<PackHarness> _packs;

        public Hotel()
        {
            var fakes = new Fakes();

            HotelTextFakes.Use(fakes, _ => "A text");
            _assets = new AssetFolder(Db);

            var config = Options.Create(new AchievementConfig());

            Achievements = new AchievementCatalog(
                Db,
                fakes.Create<ICurrencyTypeProvider>(),
                config,
                fakes.Create<IHotelTextProvider>(),
                new AchievementBadgeAssets(config, store: _assets.Store)
            );
            _files = new AssetFiles(
                Db,
                _assets.Store,
                TimeProvider.System,
                NullLogger<AssetFiles>.Instance,
                retry: new Retry(this)
            );
            _packs = new Lazy<PackHarness>(() =>
                new PackHarness(
                    Db,
                    new ImageContentSection(_files, _assets.Store),
                    new SoundContentSection(_files, _assets.Store),
                    new AchievementContentSection(Achievements)
                )
            );
        }

        public SqliteDb Db { get; } = new();

        public AchievementCatalog Achievements { get; }

        public PackHarness Packs => _packs.Value;

        public void Dispose()
        {
            Packs.Dispose();
            _assets.Dispose();
            Db.Dispose();
        }

        /// <summary>A file of the asset folder, by its path there.</summary>
        public byte[] FileAt(string path) =>
            File.ReadAllBytes(Path.Combine(_assets.Store.Root, path));

        /// <summary>Staff import a badge's picture, as the panel does.</summary>
        public Task ImportBadgeAsync(string code, CancellationToken ct) =>
            _files.KeepAsync(
                AssetBundleKind.Badge,
                $"{code}.gif",
                TestPictures.Gif(code),
                PackHarness.STAFF,
                ct
            );

        /// <summary>The hotel's own packs, which are made of the files that tell them.</summary>
        private sealed class Retry(Hotel hotel) : IPackRetry
        {
            public Task ArrivedAsync(IReadOnlyCollection<string> arrived, CancellationToken ct) =>
                hotel.Packs.Installer.ArrivedAsync(arrived, ct);
        }
    }
}
