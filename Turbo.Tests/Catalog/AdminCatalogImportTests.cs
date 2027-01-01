using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Catalog;
using Turbo.Admin.Content;
using Turbo.Catalog.Editing;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Texts;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Tests.Catalog.CatalogFixture;

namespace Turbo.Tests.Catalog;

/// <summary>
/// Taking Habbo's catalogues in from a JSON capture: the plan changes nothing and says what would
/// be added, changed, moved and left out; applying makes the Builders Club's pages under the tab
/// it opens on, with their offers in the capture's order, as one step to undo; taken in once, the
/// same capture has nothing left to do; a page here that the capture has becomes what the capture
/// has, the offers it does not list deleted; pages shown in the normal catalogue are never changed
/// by the Builders Club's, and the pages a capture lacks stay unless asked to go, when they are
/// deleted. What is sold by hand (a limited series, a club gift, a membership) is never deleted,
/// and a page set safe from imports is left as it is. An offer the capture hides is hidden here.
/// Both catalogues of one capture are one step; an offer Habbo moved to another page is moved here
/// rather than made again. Habbo's featured items replace this hotel's, ending when Habbo's do.
/// A currency the capture's prices are in that this hotel lacks is added when asked, named as the
/// client names it, and never one staff turned off.
/// </summary>
public sealed class AdminCatalogImportTests : IDisposable
{
    private static readonly PlayerId Editor = 1;

    private const int SOFA = 20;
    private const int FIRE = 21;
    private const int GOLD_BAR = 22;

    private readonly CatalogFixture _catalog = new();
    private readonly CatalogEditService _service;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AdminCatalogImportTests()
    {
        _catalog.Fakes.Handlers["GetOnlinePlayerIds"] = _ => (IReadOnlyCollection<PlayerId>)[];
        _service = new CatalogEditService(
            _catalog.Db,
            _catalog.Definitions,
            _catalog.NormalProvider(),
            _catalog.BuildersClubProvider(),
            _catalog.Fakes.Create<ISessionGateway>(),
            _catalog.Fakes.Create<IGrainFactory>(),
            new CapturingLogger<ICatalogEditService>()
        );

        _catalog.AddDefinition(SOFA, "bc_sofa");
        _catalog.AddDefinition(FIRE, "bc_fire");
        _catalog.AddDefinition(GOLD_BAR, "CF_50_goldbar");
    }

    public void Dispose() => _catalog.Dispose();

    private AdminCatalogImport Importer =>
        new(
            _catalog.Db,
            _service,
            new AdminCurrencyEditor(
                _catalog.Db,
                _catalog.Fakes.Create<ICurrencyTypeProvider>(),
                _catalog.Fakes.Create<IAchievementCatalog>(),
                new CapturingLogger<AdminCurrencyEditor>()
            ),
            new AdminCurrencyNames(
                _catalog.Db,
                _catalog.Fakes.Create<IGamedataVariableService>(),
                _catalog.Fakes.Create<IHotelTextProvider>()
            ),
            new CapturingLogger<AdminCatalogImport>()
        );

    private static CatalogCaptureOffer Offer(
        int id,
        string className,
        string type = "s",
        string extra = "",
        int credits = 3,
        bool visible = true
    ) =>
        new(
            id,
            className,
            credits,
            0,
            0,
            true,
            true,
            0,
            [new(type, id, extra, 1, className)],
            visible
        );

    private static CatalogCaptureNode Node(
        int id,
        string name,
        string title,
        bool visible = true,
        params CatalogCaptureNode[] children
    ) => new(visible, 7, id, name, title, children);

    private static CatalogCapturePageEntry Page(int id, params CatalogCaptureOffer[] offers) =>
        new(new CatalogCapturePage(id, "default_3x3", new(["header"], ["text"]), offers));

    /// <summary>
    /// Habbo's tree as its client gets it: root, the one "furni" category, a page of blocks and
    /// a heading with a page of fire under it, and a hidden page. The blocks page lists its
    /// offers twice over, as a capture can.
    /// </summary>
    private static CatalogImportRequest Capture(
        bool removeUnknownPages = false,
        string blocksTitle = "Building Blocks",
        int sofaCredits = 3
    )
    {
        var blocks = new[]
        {
            Offer(900, "bc_sofa", credits: sofaCredits),
            Offer(901, "poster", "i", "42"),
            Offer(902, "CF_50_goldbar"),
            Offer(903, "bc_unknown"),
        };

        return new(
            new CatalogCapture(
                new CatalogCaptureIndex(
                    Node(
                        -1,
                        "root",
                        "",
                        true,
                        Node(
                            2000,
                            "furni",
                            "Furni",
                            true,
                            Node(2001, "bc_blocks", blocksTitle),
                            Node(-1, "bc_heading", "Themes", true, Node(2003, "bc_fire", "Fire")),
                            Node(2004, "bc_secret", "Secret", visible: false)
                        )
                    )
                ),
                new Dictionary<string, CatalogCapturePageEntry>
                {
                    ["2000"] = Page(2000),
                    ["2001"] = Page(2001, [.. blocks, .. blocks]),
                    ["2003"] = Page(2003, Offer(904, "bc_fire")),
                    ["2004"] = Page(2004, Offer(905, "bc_sofa")),
                }
            ),
            removeUnknownPages,
            Publish: false
        );
    }

    private string Rows(Func<string, bool>? where = null)
    {
        using var db = _catalog.Db.CreateDbContext();

        var lines = db
            .CatalogPages.AsNoTracking()
            .OrderBy(x => x.Id)
            .ToList()
            .Select(x =>
                $"page {x.Id} {x.ParentEntityId} {x.Localization} {x.Name} {x.Icon} {x.Layout} {x.SortOrder} {x.Display}"
            )
            .Concat(
                db.CatalogOffers.AsNoTracking()
                    .Include(x => x.Products)
                    .OrderBy(x => x.Id)
                    .ToList()
                    .Select(x =>
                        $"offer {x.Id} {x.CatalogPageEntityId} {x.LocalizationId} {x.CostCredits} {x.SortOrder} {string.Join(',', x.Products!.Select(p => $"{p.ProductType}:{p.FurnitureDefinitionEntityId}:{p.ExtraParam}"))}"
                    )
            );

        return string.Join('\n', where is null ? lines : lines.Where(where));
    }

    private static bool NormalPage(string row) =>
        row.StartsWith("page", StringComparison.Ordinal)
        && !row.Contains("BuildersClubOnly", StringComparison.Ordinal);

    [Fact]
    public async Task ThePlan_AddsTheCapturesPages_LeavesOutWhatItCannot_AndChangesNothing()
    {
        var before = Rows();

        var outcome = await Importer.PlanAsync(Capture(), Ct);

        outcome.Error.Should().BeNull();
        outcome.Value!.Normal.Should().BeNull();
        outcome.Value.Featured.Should().BeNull();
        var plan = outcome.Value.BuildersClub!;

        plan.Category.Should().Be("Furniture");
        plan.Pages.Select(x => $"{x.Path} {x.Action} {x.OffersAdded}")
            .Should()
            .Equal(
                "/furni/bc_blocks add 2",
                "/furni/bc_heading add 0",
                "/furni/bc_heading/bc_fire add 1"
            );
        plan.OffersAdded.Should().Be(3);
        plan.MissingClasses.Should().Equal("bc_unknown");
        plan.Skipped.Select(x => x.Reason)
            .Should()
            .BeEquivalentTo(
                "credit furni are never lent",
                "no furniture here is bc_unknown",
                "hidden in Habbo's Builders Club, and a page here is shown there or not in it"
            );
        plan.Skipped.Single(x => x.What == "/furni/bc_secret").Offers.Should().Be(1);
        plan.Changes.Should().BeTrue();
        plan.Saved.Should().BeFalse();
        Rows().Should().Be(before);
    }

    [Fact]
    public async Task Applying_MakesTheBuildersClubTree_UnderItsTab_AsOneStep_AndTheNormalCatalogIsAsItWas()
    {
        var normal = Rows(NormalPage);

        var outcome = await Importer.ApplyAsync(Editor, Capture(), Ct);

        outcome.Error.Should().BeNull();
        outcome.Value!.BuildersClub!.Saved.Should().BeTrue();
        _service.History.Undo.Should().ContainSingle();

        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);
        var blocks = await db.CatalogPages.SingleAsync(x => x.Name == "bc_blocks", Ct);
        var heading = await db.CatalogPages.SingleAsync(x => x.Name == "bc_heading", Ct);
        var fire = await db.CatalogPages.SingleAsync(x => x.Name == "bc_fire", Ct);

        blocks.ParentEntityId.Should().Be(FURNITURE);
        blocks.Display.Should().Be(CatalogPageDisplay.BuildersClubOnly);
        blocks.Localization.Should().Be("Building Blocks");
        blocks.ImageData.Should().Equal("header");
        heading.ParentEntityId.Should().Be(FURNITURE);
        heading.FolderOnly.Should().BeTrue("Habbo sends it as page -1: a heading with no page");
        blocks.FolderOnly.Should().BeFalse();
        fire.ParentEntityId.Should().Be(heading.Id);
        (await db.CatalogPages.AnyAsync(x => x.Name == "bc_secret", Ct)).Should().BeFalse();

        var onBlocks = await db
            .CatalogOffers.Where(x => x.CatalogPageEntityId == blocks.Id)
            .OrderBy(x => x.SortOrder)
            .Select(x => x.Products!.Single())
            .ToListAsync(Ct);
        onBlocks
            .Select(x => $"{x.ProductType}:{x.FurnitureDefinitionEntityId}:{x.ExtraParam}")
            .Should()
            .Equal($"Floor:{SOFA}:", $"Wall:{POSTER}:42");

        Rows(NormalPage).Should().Be(normal);
    }

    [Fact]
    public async Task TakenInOnce_TheSameCapture_HasNothingLeftToDo()
    {
        (await Importer.ApplyAsync(Editor, Capture(), Ct)).Error.Should().BeNull();
        var after = Rows();

        var first = (await Importer.PlanAsync(Capture(), Ct)).Value!.BuildersClub!;
        var second = (await Importer.PlanAsync(Capture(), Ct)).Value!.BuildersClub!;
        var again = (await Importer.ApplyAsync(Editor, Capture(), Ct)).Value!.BuildersClub!;

        foreach (var plan in new[] { first, second, again })
        {
            plan.Changes.Should().BeFalse();
            plan.OffersAdded.Should().Be(0);
            plan.OffersUnchanged.Should().Be(3);
            plan.Pages.Should().OnlyContain(x => x.Action == CatalogImportPageChange.UNCHANGED);
        }

        again.Saved.Should().BeFalse();
        _service.History.Undo.Should().ContainSingle();
        Rows().Should().Be(after);
    }

    [Fact]
    public async Task APageHereThatTheCaptureHas_IsBroughtInLine_TitleAndPrice()
    {
        (await Importer.ApplyAsync(Editor, Capture(), Ct)).Error.Should().BeNull();

        var plan = (await Importer.PlanAsync(Capture(blocksTitle: "Blocks", sofaCredits: 9), Ct))
            .Value!
            .BuildersClub!;

        var blocks = plan.Pages.Single(x => x.Name == "bc_blocks");
        blocks.Action.Should().Be(CatalogImportPageChange.UPDATE);
        blocks.Fields.Should().Equal("title");
        blocks.OffersChanged.Should().Be(1);
        plan.OffersAdded.Should().Be(0);

        (await Importer.ApplyAsync(Editor, Capture(blocksTitle: "Blocks", sofaCredits: 9), Ct))
            .Error.Should()
            .BeNull();

        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);
        var page = await db.CatalogPages.SingleAsync(x => x.Name == "bc_blocks", Ct);
        page.Localization.Should().Be("Blocks");
        (
            await db
                .CatalogOffers.Where(x => x.CatalogPageEntityId == page.Id)
                .Select(x => new
                {
                    x.CostCredits,
                    Definition = x.Products!.Single().FurnitureDefinitionEntityId,
                })
                .ToListAsync(Ct)
        )
            .Single(x => x.Definition == SOFA)
            .CostCredits.Should()
            .Be(9);
        (await Importer.PlanAsync(Capture(blocksTitle: "Blocks", sofaCredits: 9), Ct))
            .Value!.Changes.Should()
            .BeFalse();
    }

    [Fact]
    public async Task TheBuildersClubPagesTheCaptureLacks_StayUnlessAskedToGo()
    {
        (await Importer.ApplyAsync(Editor, Capture(), Ct)).Error.Should().BeNull();

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
            (await db.CatalogPages.SingleAsync(x => x.Id == BUILDERS_PAGE, Ct))
                .Display.Should()
                .Be(CatalogPageDisplay.BuildersClubOnly);

        var plan = (await Importer.PlanAsync(Capture(removeUnknownPages: true), Ct))
            .Value!
            .BuildersClub!;
        plan.PagesTakenOut.Select(x => $"{x.PageId} {x.Action} {string.Join(',', x.Fields)}")
            .Should()
            .Equal($"{BUILDERS_PAGE} remove ");

        (await Importer.ApplyAsync(Editor, Capture(removeUnknownPages: true), Ct))
            .Error.Should()
            .BeNull();

        (await SavedPageAsync(BUILDERS_PAGE)).Should().BeNull();
        (await SavedPageAsync(CHILD))
            .Should()
            .NotBeNull("the normal catalogue's are not its to take");
        (await Importer.PlanAsync(Capture(removeUnknownPages: true), Ct))
            .Value!.Changes.Should()
            .BeFalse();
    }

    [Fact]
    public async Task NoIndex_IsRefusedWithWhy()
    {
        var outcome = await Importer.PlanAsync(new CatalogImportRequest(null, false, false), Ct);

        outcome.Value.Should().BeNull();
        outcome.Error.Should().Contain("neither the normal catalogue's index");
    }

    /// <summary>The names the client here has for letters (104) and two seasons of snowflakes (102, 103), as Habbo's variables and texts do.</summary>
    private void TheClientNamesItsCurrencies()
    {
        _catalog.Fakes.Handlers["GetValuesAsync"] = _ =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(
                new Dictionary<string, string>
                {
                    ["activitypoint.name.102"] = "\"${seasonalcurrency.id.102}.currency.name\"",
                    ["activitypoint.name.103"] = "\"${seasonalcurrency.id.103}.currency.name\"",
                    ["activitypoint.name.104"] = "\"${seasonalcurrency.id.104}.currency.name\"",
                    ["seasonalcurrency.id.102"] = "\"snowflakes\"",
                    ["seasonalcurrency.id.103"] = "\"snowflakes\"",
                    ["seasonalcurrency.id.104"] = "\"letter\"",
                }
            );
        _catalog.Fakes.Handlers["GetTextsAsync"] = _ =>
            Task.FromResult(
                new HotelTexts(
                    new Dictionary<string, string>
                    {
                        ["snowflakes.currency.name"] = "Snowflakes",
                        ["letter.currency.name"] = "Letters",
                    }
                )
            );
    }

    /// <summary>A sofa for each price, in activity points of its type, on a page of its own.</summary>
    private static CatalogImportRequest PricedIn(
        bool addMissingCurrencies,
        params (int Cost, int Type)[] prices
    ) =>
        NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = Page(FURNITURE),
                [$"{LAMPS}"] = Page(
                    LAMPS,
                    [
                        .. prices.Select(
                            (x, i) =>
                                Offer(9100 + i, "bc_sofa", credits: 1 + i) with
                                {
                                    CostCurrency = x.Cost,
                                    CostCurrencyType = x.Type,
                                }
                        ),
                    ]
                ),
            },
            false,
            Node(FURNITURE, "furniture", "Furniture", true, Node(LAMPS, "season", "Season"))
        ) with
        {
            AddMissingCurrencies = addMissingCurrencies,
        };

    private async Task<List<string>> CurrenciesAsync()
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        return
        [
            .. (await db.CurrencyTypes.OrderBy(x => x.Id).ToListAsync(Ct)).Select(x =>
                $"{x.Name} {x.CurrencyType} {x.ActivityPointType} {(x.Enabled ? "on" : "off")}"
            ),
        ];
    }

    /// <summary>What the season's page sells, each price with the name of the currency it is in.</summary>
    private async Task<List<string>> SeasonPricesAsync()
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        return
        [
            .. (
                await db
                    .CatalogOffers.Where(x => x.Page.Name == "season")
                    .OrderBy(x => x.CostCredits)
                    .Select(x => new
                    {
                        x.CostCredits,
                        x.CostCurrency,
                        Currency = db
                            .CurrencyTypes.Where(c => c.Id == x.CurrencyTypeId)
                            .Select(c => c.Name)
                            .FirstOrDefault(),
                    })
                    .ToListAsync(Ct)
            ).Select(x => $"{x.CostCredits} + {x.CostCurrency} {x.Currency}".TrimEnd()),
        ];
    }

    private static readonly string[] OurCurrencies =
    [
        "credits Credits  on",
        "duckets ActivityPoints 0 on",
        "diamonds ActivityPoints 5 on",
    ];

    [Fact]
    public async Task AskedTo_AnImportAddsTheCurrenciesItsPricesAreIn_NamedAsTheClientNamesThem()
    {
        TheClientNamesItsCurrencies();
        var capture = PricedIn(true, (10, 104), (20, 104), (5, 102), (6, 103), (7, 5));

        var plans = (await Importer.PlanAsync(capture, Ct)).Value!;

        plans
            .Currencies.Should()
            .Equal(
                new CatalogImportCurrency(102, "snowflakes", 1),
                new CatalogImportCurrency(103, "snowflakes_103", 1),
                new CatalogImportCurrency(104, "letters", 2)
            );
        plans.Normal!.Warnings.Should().BeEmpty();
        (await CurrenciesAsync()).Should().Equal(OurCurrencies, "a plan changes nothing");

        var made = await Importer.ApplyAsync(Editor, capture, Ct);

        made.Error.Should().BeNull();
        made.Value!.Currencies.Select(x => x.Name)
            .Should()
            .Equal("snowflakes", "snowflakes_103", "letters");
        made.Value.Normal!.OffersAdded.Should().Be(5);
        (await CurrenciesAsync())
            .Should()
            .Equal([
                .. OurCurrencies,
                "snowflakes ActivityPoints 102 on",
                "snowflakes_103 ActivityPoints 103 on",
                "letters ActivityPoints 104 on",
            ]);
        (await SeasonPricesAsync())
            .Should()
            .Equal(
                "1 + 10 letters",
                "2 + 20 letters",
                "3 + 5 snowflakes",
                "4 + 6 snowflakes_103",
                "5 + 7 diamonds"
            );
        _catalog
            .Fakes.Log.Calls.Should()
            .Contain(
                x => x.Method == nameof(ICurrencyTypeProvider.ReloadAsync),
                "wallets are charged in it from the first purchase"
            );

        var again = (await Importer.PlanAsync(capture, Ct)).Value!;
        again.Changes.Should().BeFalse();
        again.Currencies.Should().BeEmpty();
    }

    [Fact]
    public async Task AnOfferHereThatCostItsCreditsOnly_IsPricedInTheCurrencyOnceItIsAdded()
    {
        TheClientNamesItsCurrencies();

        (await Importer.ApplyAsync(Editor, PricedIn(false, (10, 104)), Ct)).Error.Should().BeNull();
        (await SeasonPricesAsync()).Should().Equal("1 + 0");

        var made = (await Importer.ApplyAsync(Editor, PricedIn(true, (10, 104)), Ct)).Value!;

        made.Normal!.OffersChanged.Should().Be(1);
        made.Normal.OffersAdded.Should().Be(0);
        (await SeasonPricesAsync()).Should().Equal("1 + 10 letters");
    }

    [Fact]
    public async Task NotAskedTo_AnImportAddsNoCurrency_AndSaysWhatTheOffersCost()
    {
        TheClientNamesItsCurrencies();
        var capture = PricedIn(false, (10, 104));

        var plans = (await Importer.PlanAsync(capture, Ct)).Value!;

        plans.Currencies.Should().BeEmpty();
        plans
            .Normal!.Warnings.Should()
            .ContainSingle()
            .Which.Should()
            .Contain("type 104, which this hotel has no currency for")
            .And.Contain("unless the import adds missing currencies");

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        (await CurrenciesAsync()).Should().Equal(OurCurrencies);
        (await SeasonPricesAsync()).Should().Equal("1 + 0");
    }

    [Fact]
    public async Task ACurrencyStaffTurnedOff_IsNeitherAddedAgainNorTurnedOn()
    {
        TheClientNamesItsCurrencies();
        _catalog.Db.Insert(
            new CurrencyTypeEntity
            {
                Id = 9,
                Name = "post",
                CurrencyType = CurrencyType.ActivityPoints,
                ActivityPointType = 104,
                Enabled = false,
            }
        );
        var capture = PricedIn(true, (10, 104));

        var plans = (await Importer.PlanAsync(capture, Ct)).Value!;

        plans.Currencies.Should().BeEmpty();
        plans.Normal!.Warnings.Should().ContainSingle().Which.Should().Contain("turned off here");

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        (await CurrenciesAsync()).Should().Equal([.. OurCurrencies, "post ActivityPoints 104 off"]);
        (await SeasonPricesAsync()).Should().Equal("1 + 0");
    }

    [Fact]
    public async Task ACurrencyOnlyALeftOutOfferIsPricedIn_IsNotAdded()
    {
        TheClientNamesItsCurrencies();
        var capture = NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = Page(
                    FURNITURE,
                    Offer(9100, "no_such_furni") with
                    {
                        CostCurrency = 10,
                        CostCurrencyType = 104,
                    }
                ),
            },
            false,
            Node(FURNITURE, "furniture", "Furniture")
        ) with
        {
            AddMissingCurrencies = true,
        };

        (await Importer.PlanAsync(capture, Ct)).Value!.Currencies.Should().BeEmpty();
    }

    [Fact]
    public async Task UndoingTheImport_LeavesTheCurrencyItAdded_SoItCanBeRedone()
    {
        TheClientNamesItsCurrencies();
        (await Importer.ApplyAsync(Editor, PricedIn(true, (10, 104)), Ct)).Error.Should().BeNull();

        _service.History.Undo.Should().ContainSingle();
        (await _service.UndoAsync(Editor, Ct)).Saved.Should().BeTrue();

        (await SeasonPricesAsync()).Should().BeEmpty();
        (await CurrenciesAsync()).Should().Contain("letters ActivityPoints 104 on");

        (await _service.RedoAsync(Editor, Ct)).Saved.Should().BeTrue();
        (await SeasonPricesAsync()).Should().Equal("1 + 10 letters");
    }

    private const int LAMPS = 7;
    private const int LAMP_CHAIR = 200;

    private static readonly DateTime CapturedAt = new(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Habbo's normal catalogue: its root's tabs, and the pages it was sent by id.</summary>
    private static CatalogImportRequest NormalCapture(
        Dictionary<string, CatalogCapturePageEntry> pages,
        bool removeUnknownPages = false,
        params CatalogCaptureNode[] tabs
    ) =>
        new(
            new CatalogCapture(
                null,
                null,
                new CatalogCaptureIndex(Node(-1, "root", "", true, tabs)),
                pages,
                CapturedAt
            ),
            removeUnknownPages,
            Publish: false
        );

    /// <summary>
    /// Habbo's furniture tab, as this hotel's, with nothing on it now: the chair it sold there at
    /// 5 credits, as this hotel's tab sells it, is on <paramref name="chairPage"/> at
    /// <paramref name="credits"/>.
    /// </summary>
    private static CatalogImportRequest ChairMoved(
        string chairPage = "chairs",
        int chairPageId = CHILD,
        int credits = 5,
        bool removeUnknownPages = false
    ) =>
        NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = Page(FURNITURE),
                [$"{chairPageId}"] = Page(chairPageId, Offer(9000, "chair", credits: credits)),
            },
            removeUnknownPages,
            Node(FURNITURE, "furniture", "Furniture", true, Node(chairPageId, chairPage, "Chairs"))
        );

    private async Task<CatalogPageEntity?> SavedPageAsync(int id)
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        return await db.CatalogPages.SingleOrDefaultAsync(x => x.Id == id, Ct);
    }

    private async Task<Dictionary<int, (int PageId, int Credits, bool Visible)>> OffersAsync()
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        return await db.CatalogOffers.ToDictionaryAsync(
            x => x.Id,
            x => (x.CatalogPageEntityId, x.CostCredits, x.Visible),
            Ct
        );
    }

    [Fact]
    public async Task AnOfferHabboMovedToAnotherPage_IsMovedThere_NotMadeAgain_AndTheRestOfItsPageGoes()
    {
        var before = await OffersAsync();

        var plan = (await Importer.PlanAsync(ChairMoved(), Ct)).Value!.Normal!;

        plan.OffersMoved.Should().Be(1);
        plan.OffersAdded.Should().Be(0);
        plan.OffersRemoved.Should().Be(4, "the furniture tab's other chairs are not on Habbo's");
        plan.OffersKept.Should().Be(0);
        plan.Pages.Single(x => x.Name == "furniture").OffersRemoved.Should().Be(4);
        var chairs = plan.Pages.Single(x => x.Name == "chairs");
        chairs.Action.Should().Be(CatalogImportPageChange.UPDATE);
        chairs.OffersMoved.Should().Be(1);
        (await OffersAsync()).Should().BeEquivalentTo(before);

        (await Importer.ApplyAsync(Editor, ChairMoved(), Ct)).Error.Should().BeNull();

        var after = await OffersAsync();
        after
            .Keys.Should()
            .BeEquivalentTo([SOLD, ON_HIDDEN_PAGE], "only its own page was replaced");
        after[SOLD].PageId.Should().Be(CHILD);
        after[ON_HIDDEN_PAGE].Should().Be(before[ON_HIDDEN_PAGE]);
        (await Importer.PlanAsync(ChairMoved(), Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task AnOfferHabboMovedOntoAPageThisHotelLacks_GoesThereWithThePage_BroughtInLine()
    {
        var capture = ChairMoved("new_chairs", 6000, credits: 7);

        var plan = (await Importer.PlanAsync(capture, Ct)).Value!.Normal!;

        plan.Pages.Single(x => x.Name == "new_chairs")
            .Should()
            .Match<CatalogImportPageChange>(x =>
                x.Action == CatalogImportPageChange.ADD && x.OffersMoved == 1 && x.OffersAdded == 0
            );

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            var page = await db.CatalogPages.SingleAsync(x => x.Name == "new_chairs", Ct);
            var after = await OffersAsync();

            after.Keys.Should().BeEquivalentTo([SOLD, ON_HIDDEN_PAGE]);
            after[SOLD].Should().Be((page.Id, 7, true));
        }

        _service.History.Undo.Should().ContainSingle();
        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    private static CatalogCaptureOffer WithoutProducts(int id, string name, int price, bool gift) =>
        new(id, name, price, price, 5, gift, false, 0, [], true);

    [Fact]
    public async Task HabbosBuildersClubOffers_WhichComeWithNoProducts_AreReadFromTheirNameKeys()
    {
        var capture = NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = Page(FURNITURE),
                ["6000"] = Page(
                    6000,
                    WithoutProducts(9001, "loyalty_bc_31_days", 105, gift: true),
                    WithoutProducts(9002, "builders_club_addon_250furnis", 50, gift: true),
                    WithoutProducts(9003, "builders_club_14_days", 10_000, gift: false),
                    WithoutProducts(9004, "something_else", 1, gift: true)
                ),
            },
            false,
            Node(FURNITURE, "furniture", "Furniture", true, Node(6000, "loyalty_bc", "Diamonds"))
        );

        var plan = (await Importer.PlanAsync(capture, Ct)).Value!.Normal!;

        plan.OffersAdded.Should().Be(3);
        plan.Skipped.Select(x => x.Reason).Should().Equal("it gives nothing");

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            var offers = await db
                .CatalogOffers.Include(x => x.Products)
                .Where(x => x.Page.Name == "loyalty_bc")
                .OrderBy(x => x.SortOrder)
                .ToListAsync(Ct);

            offers
                .Select(x =>
                    (
                        x.LocalizationId,
                        x.CostCredits,
                        x.CostCurrency,
                        x.CanGift,
                        x.Products!.Single().SubscriptionType,
                        x.Products!.Single().SubscriptionDays,
                        x.Products!.Single().FurniLimitIncrease
                    )
                )
                .Should()
                .Equal(
                    ("loyalty_bc_31_days", 105, 105, true, SubscriptionType.BuildersClub, 31, 0),
                    (
                        "builders_club_addon_250furnis",
                        50,
                        50,
                        true,
                        SubscriptionType.BuildersClub,
                        0,
                        250
                    ),
                    (
                        "builders_club_14_days",
                        10_000,
                        10_000,
                        false,
                        SubscriptionType.BuildersClub,
                        14,
                        0
                    )
                );
        }

        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    /// <summary>
    /// The club page as QX's Catalog Capture writes it: Habbo's page lists no offers, so the ones
    /// its window asks for are put on it, each with its days.
    /// </summary>
    private static CatalogImportRequest ClubPage(string page = "hc_membership")
    {
        const int CLUB_PAGE = 6100;
        var offers = JsonSerializer.Deserialize<CatalogCaptureOffer[]>(
            """
            [
              { "id": 4898, "localizationId": "HABBO_CLUB_VIP_1_MONTH", "costCredits": 50, "costCurrency": 50,
                "costCurrencyType": 5, "costSilver": 0, "isRent": false, "canGift": true, "canBundle": false,
                "clubLevel": 0, "isPet": false, "previewImage": "",
                "products": [
                  { "productType": "h", "spriteId": 0, "extraParam": "", "quantity": 1, "classname": null,
                    "name": "Habbo Club, 31 days", "limitedSize": 0, "limitedLeft": 0, "subscriptionDays": 31 }
                ] },
              { "id": 4899, "localizationId": "HABBO_CLUB_VIP_3_MONTHS", "costCredits": 120, "costCurrency": 120,
                "costCurrencyType": 5, "costSilver": 0, "isRent": false, "canGift": true, "canBundle": false,
                "clubLevel": 0, "isPet": false, "previewImage": "",
                "products": [
                  { "productType": "h", "spriteId": 0, "extraParam": "", "quantity": 1, "classname": null,
                    "name": "Habbo Club, 93 days", "limitedSize": 0, "limitedLeft": 0, "subscriptionDays": 93 }
                ] },
              { "id": 4900, "localizationId": "HABBO_CLUB_UNSAID", "costCredits": 1, "costCurrency": 0,
                "costCurrencyType": 0, "canGift": true, "canBundle": false, "clubLevel": 0,
                "products": [ { "productType": "h", "spriteId": 0, "extraParam": "", "quantity": 1, "classname": null } ] }
            ]
            """,
            JsonSerializerOptions.Web
        )!;

        return NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = Page(FURNITURE),
                [$"{CLUB_PAGE}"] = new(
                    new CatalogCapturePage(CLUB_PAGE, "vip_buy", new([], []), offers)
                ),
            },
            false,
            Node(FURNITURE, "furniture", "Furniture", true, Node(CLUB_PAGE, page, "Habbo Club"))
        );
    }

    private async Task<List<string>> ClubMembershipsAsync()
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        return
        [
            .. (
                await db
                    .CatalogProducts.Where(x => x.SubscriptionType == SubscriptionType.HabboClub)
                    .Select(x => new
                    {
                        x.Offer.Page.Name,
                        x.Offer.LocalizationId,
                        x.Offer.CostCredits,
                        x.Offer.CostCurrency,
                        x.Offer.CurrencyTypeId,
                        x.Offer.CanGift,
                        x.ProductType,
                        x.SubscriptionDays,
                    })
                    .OrderBy(x => x.SubscriptionDays)
                    .ThenBy(x => x.Name)
                    .ToListAsync(Ct)
            ).Select(x =>
                $"{x.Name}: {x.LocalizationId} {x.CostCredits} + {x.CostCurrency} of {x.CurrencyTypeId}, gift {x.CanGift}, {x.ProductType} {x.SubscriptionDays} days"
            ),
        ];
    }

    /// <summary>Makes a saved offer a Habbo Club membership, as staff set one up by hand.</summary>
    private async Task SellClubByHandAsync(int offerId, int days)
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        var product = await db.CatalogProducts.SingleAsync(
            x => x.CatalogOfferEntityId == offerId,
            Ct
        );
        product.ProductType = ProductType.HabboClub;
        product.SubscriptionType = SubscriptionType.HabboClub;
        product.SubscriptionDays = days;
        product.FurnitureDefinitionEntityId = null;
        product.ExtraParam = null;
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task HabboClubMemberships_AreSoldOnTheClubPage_ForTheDaysTheCaptureSays()
    {
        var plan = (await Importer.PlanAsync(ClubPage(), Ct)).Value!.Normal!;

        plan.OffersAdded.Should().Be(2);
        plan.Warnings.Should().BeEmpty();
        plan.Skipped.Should()
            .ContainSingle()
            .Which.Reason.Should()
            .Be("it is a Habbo Club membership, and the capture does not say of how many days");

        (await Importer.ApplyAsync(Editor, ClubPage(), Ct)).Error.Should().BeNull();

        (await ClubMembershipsAsync())
            .Should()
            .Equal(
                $"hc_membership: HABBO_CLUB_VIP_1_MONTH 50 + 50 of {DIAMONDS_ROW}, gift True, HabboClub 31 days",
                $"hc_membership: HABBO_CLUB_VIP_3_MONTHS 120 + 120 of {DIAMONDS_ROW}, gift True, HabboClub 93 days"
            );
        (await Importer.PlanAsync(ClubPage(), Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task AMembershipByHandOnTheClubPage_BecomesHabbosOfItsLength_AndOneOfAnotherLengthStays()
    {
        await SellClubByHandAsync(IN_DUCKETS, 31);
        await SellClubByHandAsync(IN_DIAMONDS, 7);

        // The page the two are on is the capture's club page.
        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            (await db.CatalogPages.SingleAsync(x => x.Id == CHILD, Ct)).Name = "hc_membership";

            foreach (var id in new[] { IN_DUCKETS, IN_DIAMONDS })
                (await db.CatalogOffers.SingleAsync(x => x.Id == id, Ct)).CatalogPageEntityId =
                    CHILD;

            await db.SaveChangesAsync(Ct);
        }

        var plan = (await Importer.PlanAsync(ClubPage(), Ct)).Value!.Normal!;
        plan.Warnings.Should().BeEmpty();
        plan.OffersKept.Should().Be(1);

        (await Importer.ApplyAsync(Editor, ClubPage(), Ct)).Error.Should().BeNull();

        var sold = await ClubMembershipsAsync();
        sold.Should().HaveCount(3);
        sold[0].Should().EndWith(" 7 days");
        sold[1]
            .Should()
            .Be(
                $"hc_membership: HABBO_CLUB_VIP_1_MONTH 50 + 50 of {DIAMONDS_ROW}, gift True, HabboClub 31 days"
            );
        sold[2].Should().Contain("HABBO_CLUB_VIP_3_MONTHS");
        (await OffersAsync())[IN_DUCKETS].Should().Be((CHILD, 50, true), "it keeps its id");
    }

    [Fact]
    public async Task AMembershipByHandOnAnotherPage_AsLongAsHabbos_IsNamedInThePlan_AsTheClubWindowListsBoth()
    {
        await SellClubByHandAsync(IN_DUCKETS, 31);

        string name;

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
            name = (await db.CatalogOffers.SingleAsync(x => x.Id == IN_DUCKETS, Ct)).LocalizationId;

        (await Importer.PlanAsync(ClubPage(), Ct))
            .Value!.Normal!.Warnings.Should()
            .ContainSingle()
            .Which.Should()
            .Contain("The club window lists both")
            .And.Contain($"{name} on Furniture");
    }

    private void LimitedSeriesOn(int offerId) =>
        _catalog.Db.Insert(
            new LtdSeriesEntity
            {
                CatalogProductEntityId = offerId,
                TotalQuantity = 10,
                RemainingQuantity = 10,
                RaffleWindowSeconds = 30,
                IsActive = true,
            }
        );

    [Fact]
    public async Task ALimitedSeries_IsNeitherMovedNorDeleted_AndAHiddenOfferIsNotTheOneMoved()
    {
        LimitedSeriesOn(SOLD);

        (await Importer.PlanAsync(ChairMoved(), Ct)).Value!.Normal!.OffersKept.Should().Be(1);
        (await Importer.ApplyAsync(Editor, ChairMoved(), Ct)).Error.Should().BeNull();

        var after = await OffersAsync();
        after[SOLD].PageId.Should().Be(FURNITURE);
        after.Should().NotContainKey(HIDDEN_OFFER, "only what Habbo sells on the page stays on it");
        after
            .Where(x => x.Value.PageId == CHILD)
            .Should()
            .ContainSingle("another of the chairs moves instead")
            .Which.Value.Should()
            .Be((CHILD, 5, true));
        (await Importer.PlanAsync(ChairMoved(), Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task AClubGiftAndAMembership_StayOnThePageTheCaptureReplaces()
    {
        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            (await db.CatalogOffers.SingleAsync(x => x.Id == IN_DUCKETS, Ct)).ClubGiftDaysRequired =
                31;

            var membership = await db.CatalogProducts.SingleAsync(x => x.Id == IN_DIAMONDS, Ct);
            membership.ProductType = ProductType.HabboClub;
            membership.SubscriptionType = SubscriptionType.HabboClub;
            membership.FurnitureDefinitionEntityId = null;
            await db.SaveChangesAsync(Ct);
        }

        (await Importer.ApplyAsync(Editor, ChairMoved(), Ct)).Error.Should().BeNull();

        (await OffersAsync())
            .Where(x => x.Value.PageId == FURNITURE)
            .Select(x => x.Key)
            .Should()
            .BeEquivalentTo([IN_DUCKETS, IN_DIAMONDS]);
    }

    [Fact]
    public async Task AnOfferTheCaptureHides_IsHiddenHere_AndThePageSellsJustWhatTheCaptureHas()
    {
        var capture = NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = Page(
                    FURNITURE,
                    Offer(9000, "chair", credits: 5),
                    Offer(9001, "chair", credits: 5, visible: false),
                    Offer(9002, "bc_sofa", credits: 8, visible: false)
                ),
                [$"{CHILD}"] = Page(CHILD, Offer(9003, "bc_fire", credits: 2, visible: false)),
            },
            false,
            Node(FURNITURE, "furniture", "Furniture", true, Node(CHILD, "chairs", "Chairs"))
        );

        var plan = (await Importer.PlanAsync(capture, Ct)).Value!.Normal!;
        plan.OffersAdded.Should().Be(2);
        plan.OffersRemoved.Should().Be(3, "the capture lists none of the chairs in other prices");
        plan.OffersUnchanged.Should().Be(2, "the hidden chair here is the one it hides");

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        var after = await OffersAsync();
        after[SOLD].Should().Be((FURNITURE, 5, true));
        after[HIDDEN_OFFER].Should().Be((FURNITURE, 5, false));
        after
            .Where(x => x.Key is not (SOLD or HIDDEN_OFFER or ON_HIDDEN_PAGE))
            .Select(x => x.Value)
            .Should()
            .BeEquivalentTo([(FURNITURE, 8, false), (CHILD, 2, false)]);
        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    private async Task MakeSafeAsync(params int[] pageIds)
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        foreach (
            var page in await db.CatalogPages.Where(x => pageIds.Contains(x.Id)).ToListAsync(Ct)
        )
            page.SafeFromImports = true;

        await db.SaveChangesAsync(Ct);
    }

    /// <summary>A page and its offers, column by column but for its number among the pages beside it.</summary>
    private async Task<string> PageAsItIsAsync(int id)
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);
        var page = await db.CatalogPages.SingleAsync(x => x.Id == id, Ct);
        var offers = await db
            .CatalogOffers.Where(x => x.CatalogPageEntityId == id)
            .OrderBy(x => x.Id)
            .Select(x => $"{x.Id} {x.CostCredits} {x.CostCurrency} {x.Visible} {x.SortOrder}")
            .ToListAsync(Ct);

        return $"{page.ParentEntityId} {page.Localization} {page.Name} {page.Icon} {page.Layout} {page.Display} [{string.Join('|', page.ImageData ?? [])}] [{string.Join('|', page.TextData ?? [])}] {string.Join(", ", offers)}";
    }

    [Fact]
    public async Task ASafePageTheCaptureHas_IsLeftAsItIs_AndThePagesUnderItAreStillTakenIn()
    {
        await MakeSafeAsync(FURNITURE);
        var before = await PageAsItIsAsync(FURNITURE);
        var capture = NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = Page(FURNITURE, Offer(9000, "bc_sofa", credits: 9)),
                [$"{CHILD}"] = Page(CHILD, Offer(9001, "chair", credits: 5)),
                ["6000"] = Page(6000, Offer(9002, "bc_fire")),
            },
            true,
            Node(
                FURNITURE,
                "furniture",
                "Habbo's Furniture",
                true,
                Node(CHILD, "chairs", "Habbo's Chairs"),
                Node(6000, "new_fire", "Fire")
            )
        );

        var plan = (await Importer.PlanAsync(capture, Ct)).Value!.Normal!;
        plan.Pages.Single(x => x.PageId == FURNITURE)
            .Should()
            .Match<CatalogImportPageChange>(x =>
                x.Action == CatalogImportPageChange.SAFE && x.Fields.Length == 0
            );
        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        (await PageAsItIsAsync(FURNITURE)).Should().Be(before);
        (await SavedPageAsync(CHILD))!.Localization.Should().Be("Habbo's Chairs");
        (await OffersAsync())[ON_HIDDEN_PAGE]
            .Should()
            .Be((CHILD, 5, true), "the chair comes from the page that goes, not from the safe one");

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
            (await db.CatalogPages.SingleAsync(x => x.Name == "new_fire", Ct))
                .ParentEntityId.Should()
                .Be(FURNITURE);

        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task ASafePageTheCaptureLacks_StaysWhenUnknownPagesGo_AndSoDoThePagesThatLeadToIt()
    {
        // A safe page in both catalogues, under a page in both that is not.
        _catalog.Db.Insert(CatalogFixture.Page(LAMPS, FURNITURE, "Lamps", CatalogPageDisplay.Both));
        _catalog.Db.Insert(CatalogFixture.Page(8, LAMPS, "Custom", CatalogPageDisplay.Both));
        _catalog.AddOffer(LAMP_CHAIR, 8, credits: 5);
        await MakeSafeAsync(8, HIDDEN_PAGE);
        var custom = await PageAsItIsAsync(8);
        var hidden = await PageAsItIsAsync(HIDDEN_PAGE);
        var lamps = await PageAsItIsAsync(LAMPS);

        foreach (
            var capture in new[]
            {
                ChairMoved(removeUnknownPages: true),
                Capture(removeUnknownPages: true),
            }
        )
        {
            var applied = (await Importer.ApplyAsync(Editor, capture, Ct));
            applied.Error.Should().BeNull();
            var plan = (applied.Value!.Normal ?? applied.Value.BuildersClub)!;
            plan.Pages.Where(x => x.Action == CatalogImportPageChange.SAFE)
                .Select(x => x.Path)
                .Should()
                .Contain("/furniture/lamps/custom");
            plan.PagesTakenOut.Select(x => x.PageId).Should().NotContain([8, LAMPS, HIDDEN_PAGE]);
        }

        (await PageAsItIsAsync(8)).Should().Be(custom);
        (await PageAsItIsAsync(HIDDEN_PAGE)).Should().Be(hidden);
        (await PageAsItIsAsync(LAMPS))
            .Should()
            .Be(lamps, "without it the safe page is unreachable");
        (await SavedPageAsync(BUILDERS_PAGE)).Should().BeNull("nothing keeps that one");
    }

    [Fact]
    public async Task ASafePage_KeepsItsPlaceAmongThePagesTheCapturePutsInOrder()
    {
        const int CUSTOM = 8;

        _catalog.Db.Insert(CatalogFixture.Page(CUSTOM, FURNITURE, "Custom", sort: 1));
        _catalog.Db.Insert(CatalogFixture.Page(LAMPS, FURNITURE, "Lamps", sort: 2));
        await MakeSafeAsync(CUSTOM);
        var capture = NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = Page(FURNITURE),
                [$"{CHILD}"] = Page(CHILD),
                [$"{LAMPS}"] = Page(LAMPS),
            },
            false,
            Node(
                FURNITURE,
                "furniture",
                "Furniture",
                true,
                Node(LAMPS, "lamps", "Lamps"),
                Node(CHILD, "chairs", "Chairs")
            )
        );

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);
        (
            await db
                .CatalogPages.Where(x =>
                    x.ParentEntityId == FURNITURE && x.Display == CatalogPageDisplay.Regular
                )
                .OrderBy(x => x.SortOrder)
                .Select(x => x.Id)
                .ToListAsync(Ct)
        )
            .Should()
            .Equal(LAMPS, CUSTOM, CHILD);
        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task ASafePageOfOneCatalogue_IsNotMadeTheOthers_WhichGetsItsOwnOfThatName()
    {
        // Habbo shows a page of one name in both catalogues; here it is a safe page of the normal one.
        await MakeSafeAsync(CHILD);
        var before = await PageAsItIsAsync(CHILD);
        var capture = new CatalogImportRequest(
            ChairMoved().Capture! with
            {
                BcIndex = new CatalogCaptureIndex(
                    Node(
                        -1,
                        "root",
                        "",
                        true,
                        Node(2000, "furni", "Furni", true, Node(2001, "chairs", "Lent chairs"))
                    )
                ),
                BcPages = new() { ["2001"] = Page(2001, Offer(900, "bc_sofa")) },
            },
            RemoveUnknownPages: false,
            Publish: false
        );

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        (await PageAsItIsAsync(CHILD)).Should().Be(before);

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
            (
                await db
                    .CatalogPages.Where(x => x.Name == "chairs" && x.Id != CHILD)
                    .Select(x => new { x.Localization, x.Display })
                    .ToListAsync(Ct)
            )
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be(
                    new
                    {
                        Localization = "Lent chairs",
                        Display = CatalogPageDisplay.BuildersClubOnly,
                    }
                );

        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task APageAboveASafeOne_ThatTheCaptureHasUnderIt_StaysWhereItIs()
    {
        // Here the chairs lead to the safe page; at Habbo they are under it.
        _catalog.Db.Insert(CatalogFixture.Page(LAMPS, CHILD, "Lamps"));
        await MakeSafeAsync(LAMPS);
        var capture = NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = Page(FURNITURE),
                [$"{LAMPS}"] = Page(LAMPS),
                [$"{CHILD}"] = Page(CHILD),
            },
            false,
            Node(
                FURNITURE,
                "furniture",
                "Furniture",
                true,
                Node(LAMPS, "lamps", "Lamps", true, Node(CHILD, "chairs", "Seats"))
            )
        );

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        (await SavedPageAsync(LAMPS))!.ParentEntityId.Should().Be(CHILD);
        var chairs = (await SavedPageAsync(CHILD))!;
        chairs.ParentEntityId.Should().Be(FURNITURE);
        chairs.Localization.Should().Be("Seats", "only where it is can't follow the capture");
        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task APageTheCaptureHas_TakesItsTitleIconLayoutImagesAndTexts()
    {
        var capture = NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = new(
                    new CatalogCapturePage(
                        FURNITURE,
                        "spaces_new",
                        new(["habbo_header", "habbo_teaser"], ["Habbo's text"]),
                        []
                    )
                ),
            },
            false,
            Node(FURNITURE, "furniture", "Habbo's Furniture")
        );

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        var page = (await SavedPageAsync(FURNITURE))!;
        page.Localization.Should().Be("Habbo's Furniture");
        page.Icon.Should().Be(7);
        page.Layout.Should().Be("spaces_new");
        page.ImageData.Should().Equal("habbo_header", "habbo_teaser");
        page.TextData.Should().Equal("Habbo's text");
    }

    [Fact]
    public async Task APageTheCaptureNeverOpened_KeepsWhatItShowsAndSells()
    {
        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            var ours = await db.CatalogPages.SingleAsync(x => x.Id == FURNITURE, Ct);
            ours.Layout = "spaces_new";
            ours.TextData = ["Ours"];
            await db.SaveChangesAsync(Ct);
        }

        var before = await OffersAsync();
        var capture = NormalCapture([], true, Node(FURNITURE, "furniture", "Renamed"));

        var plan = (await Importer.PlanAsync(capture, Ct)).Value!.Normal!;
        plan.Warnings.Should().ContainSingle(x => x.Contains("never opened"));
        plan.OffersKept.Should().Be(5);

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        var page = (await SavedPageAsync(FURNITURE))!;
        page.Localization.Should().Be("Renamed", "the index says that much");
        page.Layout.Should().Be("spaces_new");
        page.TextData.Should().Equal("Ours");
        (await OffersAsync())
            .Where(x => x.Value.PageId == FURNITURE)
            .Should()
            .BeEquivalentTo(before.Where(x => x.Value.PageId == FURNITURE));
    }

    [Fact]
    public async Task RemovingTheUnknownPages_DeletesThemWithTheirOffers_ButForWhatTheCaptureHasElsewhere()
    {
        _catalog.Db.Insert(CatalogFixture.Page(LAMPS, FURNITURE, "Lamps"));
        _catalog.AddOffer(LAMP_CHAIR, LAMPS, credits: 9);
        _catalog.AddOffer(LAMP_CHAIR + 1, LAMPS, credits: 10);
        var capture = ChairMoved(credits: 9, removeUnknownPages: true);

        var plan = (await Importer.PlanAsync(capture, Ct)).Value!.Normal!;

        plan.PagesTakenOut.Select(x => $"{x.PageId} {x.Action} {x.OffersRemoved}")
            .Should()
            .BeEquivalentTo($"{LAMPS} remove 1", $"{HIDDEN_PAGE} remove 1");
        plan.OffersMoved.Should().Be(1);

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        (await OffersAsync())
            .Should()
            .ContainSingle("it is the chair at 9 credits")
            .Which.Should()
            .Be(KeyValuePair.Create(LAMP_CHAIR, (CHILD, 9, true)));
        (await SavedPageAsync(LAMPS)).Should().BeNull();
        (await SavedPageAsync(HIDDEN_PAGE)).Should().BeNull();
        (await SavedPageAsync(BUILDERS_PAGE))
            .Should()
            .NotBeNull("no Builders Club capture was given");
        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task AnUnknownPageThatSellsALimitedSeries_Stays_WithThePageAboveIt()
    {
        _catalog.Db.Insert(CatalogFixture.Page(LAMPS, HIDDEN_PAGE, "Lamps"));
        _catalog.AddOffer(LAMP_CHAIR, LAMPS, credits: 9);
        LimitedSeriesOn(LAMP_CHAIR);
        var capture = ChairMoved(removeUnknownPages: true);

        var plan = (await Importer.PlanAsync(capture, Ct)).Value!.Normal!;
        plan.PagesTakenOut.Should().BeEmpty();
        plan.Warnings.Should()
            .ContainSingle(x => x.Contains("limited series") && x.Contains("Lamps"));

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        (await SavedPageAsync(LAMPS))!.Display.Should().Be(CatalogPageDisplay.Regular);
        (await SavedPageAsync(HIDDEN_PAGE)).Should().NotBeNull();
        (await OffersAsync()).Should().ContainKeys(LAMP_CHAIR, ON_HIDDEN_PAGE);
    }

    [Fact]
    public async Task AnUnknownPageBothCataloguesShow_LeavesOnlyTheOneImported()
    {
        _catalog.Db.Insert(CatalogFixture.Page(LAMPS, FURNITURE, "Lamps", CatalogPageDisplay.Both));
        _catalog.AddOffer(LAMP_CHAIR, LAMPS, credits: 9);

        (await Importer.ApplyAsync(Editor, Capture(removeUnknownPages: true), Ct))
            .Error.Should()
            .BeNull();

        (await SavedPageAsync(LAMPS))!.Display.Should().Be(CatalogPageDisplay.Regular);
        (await OffersAsync()).Should().ContainKey(LAMP_CHAIR);
    }

    [Fact]
    public async Task WithBothCatalogues_WhatNeitherHasGoes_AndSoDoesTheHeadingThatOnlyLedToIt()
    {
        const int SHARED = 8;

        // A heading of the normal catalogue over a page only the Builders Club shows, and a page
        // both show: none of them Habbo's.
        _catalog.Db.Insert(CatalogFixture.Page(LAMPS, FURNITURE, "Lamps"));
        _catalog.Db.Insert(
            CatalogFixture.Page(SHARED, LAMPS, "SharedLamps", CatalogPageDisplay.Both)
        );
        _catalog.Db.Insert(
            CatalogFixture.Page(9, LAMPS, "LentLamps", CatalogPageDisplay.BuildersClubOnly)
        );
        _catalog.AddOffer(LAMP_CHAIR, SHARED, credits: 9);

        var bc = Capture().Capture!;
        var both = new CatalogImportRequest(
            ChairMoved().Capture! with
            {
                BcIndex = bc.BcIndex,
                BcPages = bc.BcPages,
            },
            RemoveUnknownPages: true,
            Publish: false
        );

        var planned = (await Importer.PlanAsync(both, Ct)).Value!;
        var applied = await Importer.ApplyAsync(Editor, both, Ct);

        applied.Error.Should().BeNull();
        planned
            .BuildersClub!.PagesTakenOut.Select(x => x.PageId)
            .Should()
            .BeEquivalentTo([LAMPS, SHARED, 9, BUILDERS_PAGE]);
        applied
            .Value!.BuildersClub!.PagesTakenOut.Should()
            .BeEquivalentTo(planned.BuildersClub.PagesTakenOut, "the plan says what is done");

        foreach (var id in new[] { LAMPS, SHARED, 9, BUILDERS_PAGE, HIDDEN_PAGE })
            (await SavedPageAsync(id)).Should().BeNull();

        (await OffersAsync()).Should().NotContainKey(LAMP_CHAIR);
        (await Importer.PlanAsync(both, Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task AnImportThatDeletes_IsUndoneInOneStep_AndBacksTheCatalogueUpFirst()
    {
        var before = _catalog.Rows();
        var capture = ChairMoved(removeUnknownPages: true);

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        var backup = (await _service.GetBackupsAsync(Ct)).Should().ContainSingle().Which;
        backup.Name.Should().Be(AdminCatalogImport.BACKUP_NAME);
        backup.Automatic.Should().BeTrue();

        _service.History.Undo.Should().ContainSingle();
        (await _service.UndoAsync(Editor, Ct)).Saved.Should().BeTrue();
        _catalog.Rows().Should().Be(before);

        // Published, it can't be undone any more: the backup is what puts it back.
        (await Importer.ApplyAsync(Editor, capture with { Publish = true }, Ct))
            .Error.Should()
            .BeNull();
        _service.History.Undo.Should().BeEmpty();
        (await _service.RollbackAsync(Editor, backup.Id, Ct)).Saved.Should().BeTrue();
        _catalog.Rows().Should().Be(before);
    }

    [Fact]
    public async Task BothCataloguesOfOneCapture_AreTakenInAsOneStep()
    {
        var bc = Capture().Capture!;
        var normal = ChairMoved().Capture!;
        var both = new CatalogImportRequest(
            normal with
            {
                BcIndex = bc.BcIndex,
                BcPages = bc.BcPages,
            },
            false,
            Publish: false
        );

        var plans = (await Importer.ApplyAsync(Editor, both, Ct)).Value!;

        plans.Normal!.Saved.Should().BeTrue();
        plans.Normal.OffersMoved.Should().Be(1);
        plans.BuildersClub!.Saved.Should().BeTrue();
        plans.BuildersClub.OffersAdded.Should().Be(3);
        _service.History.Undo.Should().ContainSingle();
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);
        (await db.CatalogPages.SingleAsync(x => x.Name == "bc_blocks", Ct))
            .Display.Should()
            .Be(CatalogPageDisplay.BuildersClubOnly);
        (await OffersAsync())[SOLD].PageId.Should().Be(CHILD);
    }

    /// <summary>A catalog with its root and nothing else, as a new hotel's.</summary>
    private async Task EmptyCatalogAsync()
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        db.RemoveRange(await db.CatalogOffers.Include(x => x.Products).ToListAsync(Ct));
        db.RemoveRange(await db.CatalogPages.Where(x => x.ParentEntityId != null).ToListAsync(Ct));
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task InACatalogWithNoTabYet_TheBuildersClubGoesUnderTheTabTheNormalCatalogueMakes()
    {
        await EmptyCatalogAsync();

        var bc = Capture().Capture!;
        var normal = NormalCapture(
            new()
            {
                ["3000"] = Page(3000),
                ["3001"] = Page(3001),
                ["3002"] = Page(3002),
            },
            false,
            Node(3000, "front", "Front"),
            Node(3001, "furni", "Furni", true, Node(3002, "chairs", "Chairs"))
        ).Capture!;
        var both = new CatalogImportRequest(
            normal with
            {
                BcIndex = bc.BcIndex,
                BcPages = bc.BcPages,
            },
            false,
            Publish: false
        );

        var planned = await Importer.PlanAsync(both, Ct);

        planned.Error.Should().BeNull();
        planned.Value!.BuildersClub!.Category.Should().Be("Furni");

        var applied = await Importer.ApplyAsync(Editor, both, Ct);

        applied.Error.Should().BeNull();
        applied.Value!.BuildersClub!.Saved.Should().BeTrue();
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);
        var tab = await db.CatalogPages.SingleAsync(x => x.Name == "furni", Ct);
        (await db.CatalogPages.SingleAsync(x => x.Name == "bc_blocks", Ct))
            .ParentEntityId.Should()
            .Be(tab.Id);

        // Alone, the Builders Club has nowhere to go, and says what to do about it.
        await EmptyCatalogAsync();

        (await Importer.PlanAsync(Capture(), Ct))
            .Error.Should()
            .Contain("take the normal catalogue in first");
    }

    private const int FRONT = 1000;
    private const int SOFAS = 6001;

    private static readonly DateTime Ends = new(2099, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private static CatalogCaptureFrontPageItem Featured(
        int position,
        string title,
        int type,
        string? page = null,
        int? offer = null,
        string? product = null,
        int seconds = 0,
        DateTime? ends = null
    ) =>
        new(
            position,
            title,
            $"catalogue/{position}.png",
            type,
            page,
            offer,
            product,
            seconds,
            ends
        );

    /// <summary>
    /// Habbo's front page bringing <paramref name="items"/>, then the furniture tab: the chairs
    /// page sells the chair (as this hotel's furniture tab does) and a limited chair, and a page
    /// of sofas this hotel has none of.
    /// </summary>
    private static CatalogImportRequest FrontPageCapture(
        params CatalogCaptureFrontPageItem[] items
    ) =>
        NormalCapture(
            new()
            {
                [$"{FRONT}"] = new(
                    new CatalogCapturePage(
                        FRONT,
                        CatalogPageLayouts.FRONTPAGE4,
                        new([], []),
                        [],
                        items
                    )
                ),
                [$"{FURNITURE}"] = Page(FURNITURE),
                [$"{CHILD}"] = Page(
                    CHILD,
                    Offer(9000, "chair", credits: 5),
                    new CatalogCaptureOffer(
                        9001,
                        "chair_ltd",
                        5,
                        0,
                        0,
                        true,
                        true,
                        0,
                        [new("s", 9001, "", 1, "chair", LimitedSize: 100)]
                    )
                ),
                [$"{SOFAS}"] = Page(SOFAS, Offer(9002, "bc_sofa", credits: 4)),
            },
            false,
            Node(FRONT, "frontpage", "Front Page"),
            Node(
                FURNITURE,
                "furniture",
                "Furniture",
                true,
                Node(CHILD, "chairs", "Chairs"),
                Node(SOFAS, "sofas", "Sofas")
            )
        );

    private void OurFeaturedItem() =>
        _catalog.Db.Insert(
            new CatalogFeaturedItemEntity
            {
                Id = 1,
                Position = 1,
                Title = "Ours",
                Image = "catalogue/ours.png",
                Type = CatalogFrontPageItemType.Page,
                Value = "furniture",
            }
        );

    private async Task<List<CatalogFeaturedItemEntity>> FeaturedAsync()
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        return await db.CatalogFeaturedItems.OrderBy(x => x.Position).ToListAsync(Ct);
    }

    [Fact]
    public async Task HabbosFeaturedItems_ReplaceThisHotels_EndingWhenHabbosDo_EachOpeningWhatItOpenedThere()
    {
        OurFeaturedItem();
        var capture = FrontPageCapture(
            Featured(1, "Chairs", 0, page: "chairs", ends: Ends),
            Featured(2, "The chair", 1, offer: 9000, seconds: 3600),
            Featured(3, "Rare chair", 1, offer: 9001),
            Featured(4, "Gone", 0, page: "chairs", ends: new DateTime(2000, 1, 1)),
            Featured(5, "Club", 2, product: "hc_promo"),
            Featured(6, "Nowhere", 0, page: "no_such_page"),
            Featured(7, "One too many", 0, page: "chairs")
        );

        var featured = (await Importer.PlanAsync(capture, Ct)).Value!.Featured!;

        featured.Changes.Should().BeTrue();
        featured
            .Items.Select(x =>
                $"{x.Position} {x.Title} {x.Type} {x.Value} {x.ExpiresAtUtc:O} {x.Note}"
            )
            .Should()
            .Equal(
                $"1 Chairs page chairs {Ends:O} ",
                $"2 The chair offer {SOLD} {CapturedAt.AddHours(1):O} Habbo's offer 9000",
                "3 Rare chair page chairs  Habbo's offer 9001 is not taken in, so it opens the page it is on",
                "4 Club product hc_promo  "
            );
        featured
            .Skipped.Select(x => $"{x.What}: {x.Reason}")
            .Should()
            .Equal(
                "featured item 4 Gone: it ended at 2000-01-01 00:00:00Z",
                "featured item 6 Nowhere: it opens the page no_such_page, which neither this catalogue nor the capture has",
                "featured item 7 One too many: the front page shows 4 at most"
            );
        (await FeaturedAsync()).Select(x => x.Title).Should().Equal("Ours");

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        (await FeaturedAsync())
            .Select(x => $"{x.Position} {x.Title} {x.Image} {x.Type} {x.Value} {x.ExpiresAt:s}")
            .Should()
            .Equal(
                $"1 Chairs catalogue/1.png Page chairs {Ends:s}",
                $"2 The chair catalogue/2.png Offer {SOLD} {CapturedAt.AddHours(1):s}",
                "3 Rare chair catalogue/3.png Page chairs ",
                "4 Club catalogue/5.png Product hc_promo "
            );
        _service.History.Undo.Should().ContainSingle();
        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task AFeaturedItemThatOpensAnOfferTheImportMakes_OpensItOnceItIsMade()
    {
        var capture = FrontPageCapture(Featured(1, "Sofa", 1, offer: 9002));

        var planned = (await Importer.PlanAsync(capture, Ct)).Value!.Featured!.Items.Single();
        planned.Value.Should().Be("9002");
        planned.Note.Should().Be("Habbo's offer 9002, which this import makes");

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);
        var sofas = await db.CatalogPages.SingleAsync(x => x.Name == "sofas", Ct);
        var sofa = await db.CatalogOffers.SingleAsync(x => x.CatalogPageEntityId == sofas.Id, Ct);
        (await FeaturedAsync())
            .Select(x => $"{x.Type} {x.Value}")
            .Should()
            .Equal($"Offer {sofa.Id}");
        _service.History.Undo.Should().ContainSingle();
        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    /// <summary>
    /// A capture of the normal catalogue alone, as QX's Catalog Capture script writes it: the
    /// fields the import has no use for, a page in a <c>page</c> entry, an end as an ISO time,
    /// and no Builders Club keys. It is read as the web host reads a request.
    /// </summary>
    [Fact]
    public async Task ACaptureAsTheCaptureScriptWritesIt_IsTakenIn()
    {
        var json = $$"""
            {
              "capture": {
                "format": "turbo-catalog-capture",
                "version": 1,
                "host": "www.habbo.com",
                "capturedAtUtc": "2099-01-01T00:00:00.0000000Z",
                "finishedAtUtc": "2099-01-01T00:05:00.0000000Z",
                "complete": true,
                "summary": { "normal": { "pagesInIndex": 3, "failedPages": [], "unresolvedSprites": [] } },
                "normalIndex": {
                  "root": {
                    "visible": true, "icon": 0, "pageId": -1, "pageName": "root", "localization": "",
                    "offerIds": [],
                    "children": [
                      { "visible": true, "icon": 7, "pageId": {{FRONT}}, "pageName": "frontpage", "localization": "Front Page", "offerIds": [], "children": [] },
                      {
                        "visible": true, "icon": 7, "pageId": {{FURNITURE}}, "pageName": "furniture", "localization": "Furniture", "offerIds": [],
                        "children": [
                          { "visible": true, "icon": 7, "pageId": {{CHILD}}, "pageName": "chairs", "localization": "Chairs", "offerIds": [9000], "children": [] }
                        ]
                      }
                    ]
                  },
                  "newAdditionsAvailable": false
                },
                "normalPages": {
                  "{{FRONT}}": { "page": {
                    "pageId": {{FRONT}}, "catalogType": "NORMAL", "layout": "frontpage4",
                    "localization": { "imageDatas": [], "textDatas": [] },
                    "offers": [], "offerId": -1, "acceptSeasonCurrencyAsCredits": false,
                    "frontPageItems": [
                      { "position": 1, "itemName": "Chairs", "itemPromoImage": "catalogue/1.png", "type": 0,
                        "cataloguePageLocation": "chairs", "productOfferId": -1, "productCode": "",
                        "expirationSeconds": 97445, "expiresAtUtc": "2099-01-02T03:04:05.0000000Z" },
                      { "position": 2, "itemName": "The chair", "itemPromoImage": "catalogue/2.png", "type": 1,
                        "cataloguePageLocation": "", "productOfferId": 9000, "productCode": "",
                        "expirationSeconds": 0, "expiresAtUtc": null }
                    ]
                  } },
                  "{{FURNITURE}}": { "page": {
                    "pageId": {{FURNITURE}}, "catalogType": "NORMAL", "layout": "default_3x3",
                    "localization": { "imageDatas": ["header"], "textDatas": ["text"] },
                    "offers": [], "offerId": -1, "acceptSeasonCurrencyAsCredits": false, "frontPageItems": null
                  } },
                  "{{CHILD}}": { "page": {
                    "pageId": {{CHILD}}, "catalogType": "NORMAL", "layout": "default_3x3",
                    "localization": { "imageDatas": ["header"], "textDatas": ["text"] },
                    "offers": [
                      { "id": 9000, "localizationId": "chair", "costCredits": 5, "costCurrency": 0, "costCurrencyType": 0,
                        "costSilver": 0, "isRent": false, "canGift": true, "canBundle": true, "clubLevel": 0,
                        "isPet": false, "previewImage": "",
                        "products": [
                          { "productType": "s", "spriteId": 9000, "extraParam": "", "quantity": 1,
                            "classname": "chair", "name": "Chair", "limitedSize": 0, "limitedLeft": 0 }
                        ] }
                    ],
                    "offerId": -1, "acceptSeasonCurrencyAsCredits": false, "frontPageItems": null
                  } }
                }
              },
              "removeUnknownPages": false,
              "publish": false
            }
            """;

        var request = JsonSerializer.Deserialize<CatalogImportRequest>(
            json,
            JsonSerializerOptions.Web
        )!;
        var plans = (await Importer.PlanAsync(request, Ct)).Value!;

        plans.BuildersClub.Should().BeNull();
        plans.Normal!.Pages.Single(x => x.Name == "chairs").OffersAdded.Should().Be(0);
        plans
            .Featured!.Items.Select(x =>
                $"{x.Position} {x.Title} {x.Image} {x.Type} {x.Value} {x.ExpiresAtUtc:O}"
            )
            .Should()
            .Equal(
                $"1 Chairs catalogue/1.png page chairs {Ends:O}",
                $"2 The chair catalogue/2.png offer {SOLD} "
            );
    }

    [Fact]
    public async Task WithNoneOfHabbosFeaturedItemsToTakeIn_ThisHotelsStay()
    {
        OurFeaturedItem();
        var capture = FrontPageCapture(
            Featured(1, "Gone", 0, page: "chairs", ends: new DateTime(2000, 1, 1))
        );

        var plans = (await Importer.PlanAsync(capture, Ct)).Value!;

        plans.Featured!.Items.Should().BeEmpty();
        plans.Featured.Changes.Should().BeFalse();
        plans.Normal!.Warnings.Should().Contain(x => x.Contains("this hotel's stay"));

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        (await FeaturedAsync()).Select(x => x.Title).Should().Equal("Ours");
    }
}
