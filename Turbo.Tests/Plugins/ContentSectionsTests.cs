using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Achievements;
using Turbo.Achievements.Configuration;
using Turbo.Achievements.Content;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Catalog;
using Turbo.Admin.Configuration;
using Turbo.Admin.Content;
using Turbo.Admin.Content.Sections;
using Turbo.Admin.Rooms;
using Turbo.Catalog.Content;
using Turbo.Catalog.Editing;
using Turbo.Catalog.Providers;
using Turbo.Navigator;
using Turbo.Navigator.Configuration;
using Turbo.Players.Providers;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Content;
using Turbo.Plugins.Data;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Primitives.Catalog.Tags;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Primitives.Texts;
using Turbo.Rooms.Providers;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// The content sections (<c>docs/packs.md</c>): currencies, room models, the navigator's tabs,
/// room categories and event categories, achievements, the recycler's levels and prizes and the
/// catalog's root, each over the editor the panel saves that data through. What one hotel packages with Make a plugin, an empty
/// hotel installs and then holds the same; installing it again changes nothing; and deleting the
/// plugin's data leaves what the hotel stands on.
/// </summary>
public sealed class ContentSectionsTests : IDisposable
{
    private const string PACK = "starter";

    private static readonly PlayerId STAFF = new(1);

    /// <summary>The seeded achievements as the source hotel numbers them: key, number, revision.</summary>
    private static readonly (string, int, int)[] SEEDED = [("explorer", 40, 1), ("regular", 41, 3)];

    private readonly ContentHotel _source = new();
    private readonly ContentHotel _fresh = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _source.Dispose();
        _fresh.Dispose();
    }

    [Fact]
    public async Task What_one_hotel_packages_an_empty_hotel_installs_and_holds_the_same()
    {
        await _source.SeedAsync(Ct);

        var package = await PackageAsync(null);

        Entries(package)
            .Should()
            .Equal(
                "content/achievements.json",
                "content/catalog-root.json",
                "content/currencies.json",
                "content/event-categories.json",
                "content/navigator-categories.json",
                "content/navigator-tabs.json",
                "content/recycler-levels.json",
                "content/recycler-prizes.json",
                "content/room-models.json",
                "manifest.json"
            );

        var install = await _fresh.InstallAsync(package, Ct);

        install.Ok.Should().BeTrue(install.Message);
        install
            .Content!.Sections.Select(x =>
                (x.Section, x.Count(PluginContentOutcome.Given), x.Items.Length, x.Unreadable)
            )
            .Should()
            .Equal(
                ("currencies", 3, 3, 0),
                ("room-models", 2, 2, 0),
                ("navigator-tabs", 2, 2, 0),
                ("navigator-categories", 2, 2, 0),
                ("event-categories", 2, 2, 0),
                ("achievements", 2, 2, 0),
                ("recycler-levels", 2, 2, 0),
                ("recycler-prizes", 3, 3, 0),
                ("catalog-root", 1, 1, 0)
            );
        (await _fresh.RowsAsync(Ct)).Should().Be(await _source.RowsAsync(Ct));

        // An achievement's number and revision are each hotel's own; what it is, is the same.
        var source = await _source.AchievementsAsync(Ct);
        var given = await _fresh.AchievementsAsync(Ct);

        source.Select(x => (x.Key, x.Id, x.Revision)).Should().Equal(SEEDED);
        given
            .Select(x => (x.Key, x.Id, x.Revision))
            .Should()
            .Equal(("explorer", 50_001, 1), ("regular", 50_000, 1));
        given.Select(x => x.Definition).Should().Equal(source.Select(x => x.Definition));

        // Installed again, every row is as the plugin gave it.
        var again = (
            await _fresh.Plugins.InstallContentAsync(
                PACK,
                _ => null,
                new PluginContentOptions(STAFF),
                dryRun: false,
                Ct
            )
        )!;

        again.Content!.Count(PluginContentOutcome.Unchanged).Should().Be(19, again.Message);
        again.Message.Should().EndWith("Its content is in the hotel as it is.");

        // On the hotel it was made from, every row is the hotel's own and equal: adopted.
        var home = await _source.InstallAsync(package, Ct);

        home.Content!.Count(PluginContentOutcome.Adopted).Should().Be(19, home.Message);
        (await _source.AchievementsAsync(Ct))
            .Select(x => (x.Key, x.Id, x.Revision))
            .Should()
            .Equal(SEEDED, "adopting publishes nothing");
    }

    [Fact]
    public async Task Deleting_the_plugins_data_leaves_what_the_hotel_stands_on()
    {
        await _source.SeedAsync(Ct);
        (await _fresh.InstallAsync(await PackageAsync(null), Ct)).Ok.Should().BeTrue();

        var plan = (await _fresh.Plugins.PlanUninstallAsync(PACK, Ct))!;

        plan.Data.Where(x => x.Kind == PluginDataKind.Content)
            .Select(x => (x.Name, x.Count, x.Detail))
            .Should()
            .Equal(
                // Credits, and the duckets an achievement pays in.
                ("Currencies", 1L, "Stay: 2 in use."),
                ("Room models", 2L, null),
                ("Navigator tabs", 2L, null),
                ("Room categories", 2L, null),
                ("Event categories", 2L, null),
                ("Achievements", 2L, null),
                ("Recycler levels", 2L, null),
                ("Recycler prizes", 3L, null),
                ("Catalog root", 0L, "Stay: 1 in use.")
            );
        (await _fresh.RowsAsync(Ct))
            .Should()
            .Be(await _source.RowsAsync(Ct), "a plan removes nothing");

        var gone = (
            await _fresh.Plugins.UninstallAsync(PACK, PluginUninstallMode.DeleteData, STAFF, Ct)
        )!;

        gone.Ok.Should().BeTrue(gone.Message);
        gone.Message.Should().Contain("16 rows its content gave");
        (await _fresh.RowsAsync(Ct))
            .Should()
            .Be(
                "currency credits Credits  True\ncurrency duckets ActivityPoints 0 True\npage root  1 default_3x3 Regular\n"
            );

        // What players may have earned is never deleted: the achievement they were shown is
        // archived as its next revision, and the one staff had hidden stays as it is.
        (await _fresh.AchievementsAsync(Ct))
            .Select(x => (x.Key, x.Revision, x.State))
            .Should()
            .Equal(
                ("explorer", 2, AchievementState.Archived),
                ("regular", 1, AchievementState.Disabled)
            );
    }

    [Fact]
    public async Task Only_the_rows_chosen_are_packaged_and_one_the_hotel_lacks_is_refused()
    {
        await _source.SeedAsync(Ct);

        (await _source.Plugins.ContentKeysAsync("room-models", Ct))!
            .Value.Should()
            .Equal("model_a", "model_b");
        (await _source.Plugins.ContentKeysAsync("currencies", Ct))!
            .Value.Should()
            .Equal("credits", "activity_points:0", "activity_points:5");
        (await _source.Plugins.ContentKeysAsync("stickers", Ct)).HasValue.Should().BeFalse();

        var package = await PackageAsync([
            new ContentSelection("room-models", ["model_b"]),
            new ContentSelection("currencies", []),
        ]);

        Entries(package).Should().Equal("content/room-models.json", "manifest.json");

        var install = await _fresh.InstallAsync(package, Ct);

        install.Content!.Sections.Single().Items.Select(x => x.Key).Should().Equal("model_b");
        (await _fresh.RowsAsync(Ct)).Should().Be("model model_b 00|00 0 1 South False\n");

        var missing = () => PackageAsync([new ContentSelection("room-models", ["model_z"])]);
        var unknown = () => PackageAsync([new ContentSelection("stickers", null)]);

        (await missing.Should().ThrowAsync<ArgumentException>()).WithMessage(
            "*the hotel has no model_z*"
        );
        (await unknown.Should().ThrowAsync<ArgumentException>()).WithMessage(
            "*no content section called stickers*"
        );
    }

    [Fact]
    public async Task A_pack_holds_the_hotels_data_and_none_of_its_client_changes()
    {
        await _source.SeedAsync(Ct);
        await _source.Maker.SaveFileAsync("logo.png", new MemoryStream([1, 2, 3]), Ct);

        ContentSelection[] tabs = [new("navigator-tabs", null)];

        Entries(await PackageAsync(tabs)).Should().Contain("wwwroot/src/logo.png");
        Entries(await PackageAsync(tabs, contentOnly: true))
            .Should()
            .Equal("content/navigator-tabs.json", "manifest.json");

        var empty = () => PackageAsync([], contentOnly: true);

        (await empty.Should().ThrowAsync<ArgumentException>()).WithMessage(
            "Choose the hotel data the new plugin holds.*"
        );
    }

    [Fact]
    public async Task A_plan_of_a_whole_pack_says_what_installing_it_does()
    {
        await _source.SeedAsync(Ct);

        var package = await PackageAsync(null);

        await using var stream = new MemoryStream(package);
        var plan = await _fresh.Plugins.PlanInstallAsync(
            stream,
            _ => null,
            new PluginContentOptions(STAFF),
            Ct
        );

        // The achievement that pays in duckets does not wait for them: the pack's own
        // currencies come first.
        plan.Ok.Should().BeTrue(plan.Message);
        plan.Content!.Count(PluginContentOutcome.Waiting).Should().Be(0, plan.Message);
        (await _fresh.RowsAsync(Ct)).Should().BeEmpty("a plan installs nothing");

        var install = await _fresh.InstallAsync(package, Ct);

        Outcomes(install).Should().Equal(Outcomes(plan));

        static (string Section, string Key, PluginContentOutcome Outcome)[] Outcomes(
            PluginActionResult result
        ) =>
            [
                .. result.Content!.Sections.SelectMany(x =>
                    x.Items.Select(item => (x.Section, item.Key, item.Outcome))
                ),
            ];
    }

    [Fact]
    public async Task A_plugins_prizes_join_a_level_the_hotel_has_and_leave_with_the_plugin_alone()
    {
        // The hotel's own table: one level, with a prize staff entered.
        await _fresh.Recycler.SaveLevelAsync(0, new RecyclerLevelRequest(1, 1), "test", Ct);
        await _fresh.Recycler.SavePrizeAsync(
            0,
            new RecyclerPrizeRequest(1, "hotel_plant"),
            "test",
            Ct
        );

        // A furni pack adds its furni to that level, brings a level of its own, and names a
        // level nobody has given odds.
        var install = await _fresh.InstallAsync(
            PluginPackages.Zip(
                "furni-pack",
                "1.0.0",
                (
                    "content/recycler-levels.json",
                    """[{ "level": 1, "odds": 7 }, { "level": 2, "odds": 30 }]"""
                ),
                (
                    "content/recycler-prizes.json",
                    """
                    [
                      { "level": 1, "furni": "pack_lamp" },
                      { "level": 2, "furni": "pack_sofa" },
                      { "level": 6, "furni": "pack_throne" }
                    ]
                    """
                )
            ),
            Ct
        );

        install.Ok.Should().BeTrue(install.Message);
        install
            .Content!.Sections.SelectMany(x => x.Items)
            .Select(x => (x.Key, x.Outcome))
            .Should()
            .Equal(
                // The hotel's level 1 keeps its odds.
                ("1", PluginContentOutcome.Kept),
                ("2", PluginContentOutcome.Given),
                ("1:pack_lamp", PluginContentOutcome.Given),
                ("2:pack_sofa", PluginContentOutcome.Given),
                ("6:pack_throne", PluginContentOutcome.Given)
            );
        (await _fresh.RowsAsync(Ct))
            .Should()
            .Be(
                "level 1 1\nlevel 2 30\nprize 1 hotel_plant\nprize 1 pack_lamp\nprize 2 pack_sofa\nprize 6 pack_throne\n"
            );

        var gone = (
            await _fresh.Plugins.UninstallAsync(
                "furni-pack",
                PluginUninstallMode.DeleteData,
                STAFF,
                Ct
            )
        )!;

        gone.Ok.Should().BeTrue(gone.Message);
        (await _fresh.RowsAsync(Ct)).Should().Be("level 1 1\nprize 1 hotel_plant\n");
    }

    /// <summary>
    /// A plugin made from the source hotel's rows: these, or every section whole; with
    /// <paramref name="contentOnly"/>, a pack.
    /// </summary>
    private async Task<byte[]> PackageAsync(
        ContentSelection[]? selections,
        bool contentOnly = false
    ) =>
        (
            await _source.Maker.ExportAsync(
                IHotelDataPlugin.KEY,
                new PluginExportRequest(
                    PACK,
                    "Starter",
                    "1.0.0",
                    null,
                    [
                        .. selections
                            ?? _source.Plugins.ContentSections.Select(x => new ContentSelection(
                                x.Name,
                                null
                            )),
                    ],
                    contentOnly
                ),
                Ct
            )
        )!;

    private static string[] Entries(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);

        return [.. archive.Entries.Select(x => x.FullName).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// A hotel with nothing in it: a relational database, the editors the panel saves through,
    /// their content sections, and the plugin system that installs and packages them.
    /// </summary>
    private sealed class ContentHotel : IDisposable
    {
        private readonly SqliteDb _db = new();
        private readonly Fakes _fakes = new();
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "turbo-content-sections-" + Guid.NewGuid().ToString("N")
        );
        private readonly NavigatorProvider _navigator;
        private readonly AdminRoomModelEditor _models;
        private readonly AdminNavigatorEditor _navigatorEditor;
        private readonly AdminCurrencyEditor _currencies;
        private readonly AchievementCatalog _achievements;
        private readonly CatalogEditService _catalog;

        /// <summary>The recycler's prize table, as staff change it.</summary>
        public AdminRecyclerEditor Recycler { get; }

        public PluginAdministration Plugins { get; }

        public HotelDataPlugin Maker { get; }

        public ContentHotel()
        {
            Directory.CreateDirectory(_folder);

            var definitions = _fakes.Create<IFurnitureDefinitionProvider>();

            _navigator = new NavigatorProvider(
                _db,
                Options.Create(new NavigatorConfig()),
                NullLogger<NavigatorProvider>.Instance
            );
            _models = new AdminRoomModelEditor(
                _db,
                new RoomModelProvider(_db, NullLogger<IRoomModelProvider>.Instance),
                Options.Create(new AdminConfig())
            );
            _navigatorEditor = new AdminNavigatorEditor(
                _db,
                _navigator,
                _fakes.Create<IGrainFactory>(),
                NullLogger<AdminNavigatorEditor>.Instance
            );

            // The hotel has a text for every key and an image for the seeded badges, so an
            // achievement players are shown is published here as on a hotel that has both.
            var badges = Path.Combine(_folder, ".badges");
            var currencyTypes = new CurrencyTypeProvider(
                _db,
                NullLogger<ICurrencyTypeProvider>.Instance
            );

            Directory.CreateDirectory(badges);

            foreach (var badge in new[] { "ACH_Explorer1", "ACH_Explorer2" })
                File.WriteAllBytes(Path.Combine(badges, badge + ".png"), []);

            HotelTextFakes.Use(_fakes, _ => "Text");
            _achievements = new AchievementCatalog(
                _db,
                currencyTypes,
                Options.Create(new AchievementConfig { BadgeAssetDirectory = badges }),
                _fakes.Create<IHotelTextProvider>()
            );
            _currencies = new AdminCurrencyEditor(
                _db,
                currencyTypes,
                _achievements,
                NullLogger<AdminCurrencyEditor>.Instance
            );
            _catalog = new CatalogEditService(
                _db,
                definitions,
                new CatalogSnapshotProvider<NormalCatalog>(
                    _db,
                    NullLogger<ICatalogSnapshotProvider<NormalCatalog>>.Instance,
                    definitions,
                    CatalogType.Normal
                ),
                new CatalogSnapshotProvider<BuildersClubCatalog>(
                    _db,
                    NullLogger<ICatalogSnapshotProvider<BuildersClubCatalog>>.Instance,
                    definitions,
                    CatalogType.BuildersClub
                ),
                _fakes.Create<ISessionGateway>(),
                _fakes.Create<IGrainFactory>(),
                NullLogger<ICatalogEditService>.Instance
            );

            Recycler = new AdminRecyclerEditor(
                _db,
                new RecyclerPrizeProvider(
                    _db,
                    definitions,
                    NullLogger<IRecyclerPrizeProvider>.Instance
                ),
                definitions,
                NullLogger<AdminRecyclerEditor>.Instance
            );

            var ledger = new PluginContentLedger(_db);
            var host = new ServiceCollection()
                .AddSingleton<IContentSection>(new CurrencyContentSection(_currencies))
                .AddSingleton<IContentSection>(new RoomModelContentSection(_models))
                .AddSingleton<IContentSection>(new NavigatorTabContentSection(_navigatorEditor))
                .AddSingleton<IContentSection>(
                    new NavigatorCategoryContentSection(_navigatorEditor)
                )
                .AddSingleton<IContentSection>(new EventCategoryContentSection(_navigatorEditor))
                .AddSingleton<IContentSection>(new AchievementContentSection(_achievements))
                .AddSingleton<IContentSection>(new RecyclerLevelContentSection(Recycler))
                .AddSingleton<IContentSection>(new RecyclerPrizeContentSection(Recycler))
                .AddSingleton<IContentSection>(new CatalogRootContentSection(_catalog, _db))
                .AddSingleton(sp => new PluginContent(
                    sp,
                    ledger,
                    NullLogger<PluginContent>.Instance
                ))
                .BuildServiceProvider();
            var content = host.GetRequiredService<PluginContent>();
            var manager = new PluginManager(
                host,
                new AssemblyProcessor([]),
                Options.Create(
                    new PluginConfig { PluginFolderPath = _folder, UploadEnabled = true }
                ),
                NullLogger<PluginManager>.Instance
            );
            var tables = new PluginTables(
                _db,
                TestDatabaseDump.Create(),
                NullLogger<PluginTables>.Instance
            );

            Plugins = new PluginAdministration(
                manager,
                tables,
                [
                    tables,
                    new PluginContentData(content, ledger, NullLogger<PluginContentData>.Instance),
                ],
                NullLogger<PluginAdministration>.Instance,
                content
            );
            Maker = new HotelDataPlugin(manager, host);
        }

        public void Dispose()
        {
            _navigator.Dispose();
            _db.Dispose();

            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }

        /// <summary>Two rows of each kind, saved as staff save them, with values no default has.</summary>
        public async Task SeedAsync(CancellationToken ct)
        {
            await _currencies.SaveManyAsync(
                [
                    new(0, new CurrencyRequest("credits", "credits", null, null)),
                    new(0, new CurrencyRequest("duckets", "activity_points", 0, null)),
                    new(0, new CurrencyRequest("diamonds", "activity_points", 5, false)),
                ],
                "test",
                dryRun: false,
                ct
            );
            await _models.SaveManyAsync(
                [
                    new(0, new RoomModelRequest("model_a", "xxx\nx00\nx00", 1, 1, 2, null)),
                    new(0, new RoomModelRequest("model_b", "00\n00", 0, 1, 4, false)),
                ],
                dryRun: false,
                ct
            );
            await _navigatorEditor.SaveContextsAsync(
                [
                    new(0, new NavigatorContextRequest("official_view", null, 0)),
                    new(0, new NavigatorContextRequest("hotel_view", false, 1)),
                ],
                dryRun: false,
                ct
            );
            await _navigatorEditor.SaveFlatCategoriesAsync(
                [
                    new(
                        0,
                        new NavigatorFlatCategoryRequest(
                            "Chat",
                            null,
                            null,
                            null,
                            null,
                            null,
                            null,
                            null,
                            null
                        )
                    ),
                    new(
                        0,
                        new NavigatorFlatCategoryRequest(
                            "Staff",
                            false,
                            true,
                            5,
                            "navigator.staff",
                            3,
                            true,
                            "staff",
                            "games"
                        )
                    ),
                ],
                dryRun: false,
                ct
            );
            await _navigatorEditor.SaveEventCategoriesAsync(
                [
                    new(0, new NavigatorEventCategoryRequest("Parties", null, 2)),
                    new(0, new NavigatorEventCategoryRequest("Quizzes", false, 40)),
                ],
                dryRun: false,
                ct
            );

            // One players are shown, paying in duckets, and one staff hid: numbered and revised
            // as a hotel that has had them a while.
            await _achievements.ImportAsync(
                [
                    new()
                    {
                        Id = 40,
                        Key = "explorer",
                        Revision = 1,
                        Category = "explore",
                        SubCategory = "rooms",
                        Order = 5,
                        DisplayMethod = 1,
                        Source = AchievementSources.VISIT,
                        Reducer = AchievementReducer.Distinct,
                        Match = new AchievementMatch { Values = ["7", "9"] },
                        Levels =
                        [
                            new() { Requirement = 1, BadgeCode = "ACH_Explorer1" },
                            new()
                            {
                                Requirement = 2,
                                BadgeCode = "ACH_Explorer2",
                                Score = 25,
                                Rewards =
                                [
                                    new()
                                    {
                                        Currency = CurrencyKind.ActivityPoints(0),
                                        Amount = 30,
                                    },
                                ],
                            },
                        ],
                    },
                    new()
                    {
                        Id = 41,
                        Key = "regular",
                        Revision = 3,
                        Category = "identity",
                        Source = AchievementSources.LOGIN,
                        Reducer = AchievementReducer.Distinct,
                        State = AchievementState.Disabled,
                        ActiveFromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
                        ActiveUntilUtc = new DateTime(2027, 1, 6, 0, 0, 0, DateTimeKind.Utc),
                        Match = new AchievementMatch { ValueFrom = AchievementValueSource.UtcDate },
                        Levels = [new() { Requirement = 3, BadgeCode = "ACH_Regular1" }],
                    },
                ],
                apply: true,
                "test",
                "Seed",
                "seed",
                ct
            );

            // A common level and a rare one, with furni this hotel has none of: a prize is
            // kept by name.
            await Recycler.SaveLevelsAsync(
                [new(0, new RecyclerLevelRequest(1, 1)), new(0, new RecyclerLevelRequest(4, 250))],
                "test",
                dryRun: false,
                ct
            );
            await Recycler.SavePrizesAsync(
                [
                    new(0, new RecyclerPrizeRequest(1, "eco_fruits1")),
                    new(0, new RecyclerPrizeRequest(4, "eco_sofa1")),
                    new(0, new RecyclerPrizeRequest(4, "eco_sofa2")),
                ],
                "test",
                dryRun: false,
                ct
            );

            var root = await _catalog.CreateRootAsync(
                STAFF,
                new CatalogPageDraft(
                    "root",
                    null,
                    1,
                    "default_3x3",
                    [],
                    [],
                    CatalogPageDisplay.Regular
                ),
                ct
            );

            root.Saved.Should().BeTrue(root.Error);
        }

        public async Task<PluginActionResult> InstallAsync(byte[] package, CancellationToken ct)
        {
            await using var stream = new MemoryStream(package);

            return await Plugins.InstallAsync(
                stream,
                _ => null,
                new PluginContentOptions(STAFF),
                ct
            );
        }

        /// <summary>
        /// The hotel's achievements by key: each with its number and revision, and as its
        /// definition reads without them.
        /// </summary>
        public async Task<(
            string Key,
            int Id,
            int Revision,
            AchievementState State,
            string Definition
        )[]> AchievementsAsync(CancellationToken ct) =>
            [
                .. (await _achievements.StoredAsync(ct))
                    .OrderBy(x => x.Key, StringComparer.Ordinal)
                    .Select(x =>
                        (
                            x.Key,
                            x.Id,
                            x.Revision,
                            x.State,
                            JsonSerializer.Serialize(x with { Id = 0, Revision = 0 })
                        )
                    ),
            ];

        /// <summary>Every row a section holds, column by column but for its id and when it was made.</summary>
        public async Task<string> RowsAsync(CancellationToken ct)
        {
            await using var db = await _db.CreateDbContextAsync(ct);
            var text = new StringBuilder();

            foreach (
                var x in await db.CurrencyTypes.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct)
            )
                text.Append(
                    $"currency {x.Name} {x.CurrencyType} {x.ActivityPointType} {x.Enabled}\n"
                );

            foreach (
                var x in await db.RoomModels.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct)
            )
                text.Append(
                    $"model {x.Name} {x.Model.Replace('\r', '|')} {x.DoorX} {x.DoorY} {x.DoorRotation} {x.Enabled}\n"
                );

            foreach (
                var x in await db
                    .NavigatorTopLevelContexts.AsNoTracking()
                    .OrderBy(x => x.SearchCode)
                    .ToListAsync(ct)
            )
                text.Append($"tab {x.SearchCode} {x.Visible} {x.OrderNum}\n");

            foreach (
                var x in await db
                    .NavigatorFlatCategories.AsNoTracking()
                    .OrderBy(x => x.Name)
                    .ToListAsync(ct)
            )
                text.Append(
                    $"category {x.Name} {x.Visible} {x.StaffOnly} {x.MinRank} {x.RequiredNode} {x.OrderNum} {x.Automatic} {x.AutomaticCategory} {x.GlobalCategory}\n"
                );

            foreach (
                var x in await db
                    .NavigatorEventCategories.AsNoTracking()
                    .OrderBy(x => x.Id)
                    .ToListAsync(ct)
            )
                // An event category's number is what the client knows it by, so it is the same
                // in both hotels; every other row's id is the hotel's own.
                text.Append($"event {x.Id} {x.Name} {x.Visible}\n");

            foreach (
                var x in await db
                    .RecyclerLevels.AsNoTracking()
                    .OrderBy(x => x.Level)
                    .ToListAsync(ct)
            )
                text.Append($"level {x.Level} {x.Odds}\n");

            foreach (
                var x in await db
                    .RecyclerPrizes.AsNoTracking()
                    .OrderBy(x => x.Level)
                    .ThenBy(x => x.Furni)
                    .ToListAsync(ct)
            )
                text.Append($"prize {x.Level} {x.Furni}\n");

            foreach (
                var x in await db.CatalogPages.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct)
            )
                text.Append($"page {x.Localization} {x.Name} {x.Icon} {x.Layout} {x.Display}\n");

            return text.ToString();
        }
    }
}
