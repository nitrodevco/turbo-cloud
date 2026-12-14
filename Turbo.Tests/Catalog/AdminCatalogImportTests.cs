using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Catalog;
using Turbo.Catalog.Editing;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Tests.Catalog.CatalogFixture;

namespace Turbo.Tests.Catalog;

/// <summary>
/// Taking Habbo's catalogues in from a JSON capture: the plan changes nothing and says what would
/// be added, changed, moved and left out; applying makes the Builders Club's pages under the tab
/// it opens on, with their offers in the capture's order, as one step to undo; taken in once, the
/// same capture has nothing left to do; a page here that has it is brought in line; pages shown
/// in the normal catalogue are never changed by the Builders Club's, and the pages a capture
/// lacks stay unless asked to go. Both catalogues of one capture are one step; an offer Habbo
/// moved to another page is moved here rather than made again, and nothing is deleted. Habbo's
/// featured items replace this hotel's, ending when Habbo's do.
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
        new(_catalog.Db, _service, new CapturingLogger<AdminCatalogImport>());

    private static CatalogCaptureOffer Offer(
        int id,
        string className,
        string type = "s",
        string extra = "",
        int credits = 3
    ) => new(id, className, credits, 0, 0, true, true, 0, [new(type, id, extra, 1, className)]);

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
        bool takeOthersOut = false,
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
            takeOthersOut,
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

        var plan = (await Importer.PlanAsync(Capture(takeOthersOut: true), Ct))
            .Value!
            .BuildersClub!;
        plan.PagesTakenOut.Select(x => $"{x.PageId} {x.Action} {string.Join(',', x.Fields)}")
            .Should()
            .Equal($"{BUILDERS_PAGE} out invisible");

        (await Importer.ApplyAsync(Editor, Capture(takeOthersOut: true), Ct))
            .Error.Should()
            .BeNull();

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
            (await db.CatalogPages.SingleAsync(x => x.Id == BUILDERS_PAGE, Ct))
                .Display.Should()
                .Be(CatalogPageDisplay.Invisible);
    }

    [Fact]
    public async Task NoIndex_IsRefusedWithWhy()
    {
        var outcome = await Importer.PlanAsync(new CatalogImportRequest(null, false, false), Ct);

        outcome.Value.Should().BeNull();
        outcome.Error.Should().Contain("neither the normal catalogue's index");
    }

    private const int LAMPS = 7;
    private const int LAMP_CHAIR = 200;

    private static readonly DateTime CapturedAt = new(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Habbo's normal catalogue: its root's tabs, and the pages it was sent by id.</summary>
    private static CatalogImportRequest NormalCapture(
        Dictionary<string, CatalogCapturePageEntry> pages,
        bool takeOthersOut = false,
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
            takeOthersOut,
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
        bool takeOthersOut = false
    ) =>
        NormalCapture(
            new()
            {
                [$"{FURNITURE}"] = Page(FURNITURE),
                [$"{chairPageId}"] = Page(chairPageId, Offer(9000, "chair", credits: credits)),
            },
            takeOthersOut,
            Node(FURNITURE, "furniture", "Furniture", true, Node(chairPageId, chairPage, "Chairs"))
        );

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
    public async Task AnOfferHabboMovedToAnotherPage_IsMovedThere_NotMadeAgain_AndNothingIsDeleted()
    {
        var before = await OffersAsync();

        var plan = (await Importer.PlanAsync(ChairMoved(), Ct)).Value!.Normal!;

        plan.OffersMoved.Should().Be(1);
        plan.OffersAdded.Should().Be(0);
        plan.OffersKept.Should().Be(4, "the furniture tab's other chairs are not on Habbo's");
        var chairs = plan.Pages.Single(x => x.Name == "chairs");
        chairs.Action.Should().Be(CatalogImportPageChange.UPDATE);
        chairs.OffersMoved.Should().Be(1);
        (await OffersAsync()).Should().BeEquivalentTo(before);

        (await Importer.ApplyAsync(Editor, ChairMoved(), Ct)).Error.Should().BeNull();

        var after = await OffersAsync();
        after.Keys.Should().BeEquivalentTo(before.Keys);
        after[SOLD].PageId.Should().Be(CHILD);
        after.Where(x => x.Key != SOLD).Should().BeEquivalentTo(before.Where(x => x.Key != SOLD));
        (await Importer.PlanAsync(ChairMoved(), Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task AnOfferHabboMovedOntoAPageThisHotelLacks_GoesThereWithThePage_BroughtInLine()
    {
        var before = await OffersAsync();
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

            after.Keys.Should().BeEquivalentTo(before.Keys);
            after[SOLD].Should().Be((page.Id, 7, true));
        }

        _service.History.Undo.Should().ContainSingle();
        (await Importer.PlanAsync(capture, Ct)).Value!.Changes.Should().BeFalse();
    }

    [Fact]
    public async Task ALimitedSeriesOrAHiddenOffer_IsNeverMoved()
    {
        _catalog.Db.Insert(
            new LtdSeriesEntity
            {
                CatalogProductEntityId = SOLD,
                TotalQuantity = 10,
                RemainingQuantity = 10,
                RaffleWindowSeconds = 30,
                IsActive = true,
            }
        );

        var before = await OffersAsync();

        (await Importer.ApplyAsync(Editor, ChairMoved(), Ct)).Error.Should().BeNull();

        var after = await OffersAsync();
        after.Keys.Should().BeEquivalentTo(before.Keys);
        after[SOLD].PageId.Should().Be(FURNITURE);
        after[HIDDEN_OFFER]
            .Should()
            .Be(before[HIDDEN_OFFER], "a hidden offer is the hotel's to show, and stays");
        after
            .Where(x => x.Value.PageId == CHILD)
            .Should()
            .ContainSingle("another of the chairs moves instead")
            .Which.Value.Should()
            .Be((CHILD, 5, true));
    }

    [Fact]
    public async Task TakingTheOtherPagesOut_MovesWhatTheCaptureHasElsewhere_OffThePagesItHides()
    {
        _catalog.Db.Insert(CatalogFixture.Page(LAMPS, FURNITURE, "Lamps"));
        _catalog.AddOffer(LAMP_CHAIR, LAMPS, credits: 9);
        var capture = ChairMoved(credits: 9, takeOthersOut: true);

        var plan = (await Importer.PlanAsync(capture, Ct)).Value!.Normal!;

        plan.PagesTakenOut.Select(x => x.PageId).Should().Equal(LAMPS);
        plan.OffersMoved.Should().Be(1);

        (await Importer.ApplyAsync(Editor, capture, Ct)).Error.Should().BeNull();

        var after = await OffersAsync();
        after[LAMP_CHAIR].PageId.Should().Be(CHILD, "it is the chair at 9 credits");
        after[SOLD].PageId.Should().Be(FURNITURE);
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);
        (await db.CatalogPages.SingleAsync(x => x.Id == LAMPS, Ct))
            .Display.Should()
            .Be(CatalogPageDisplay.Invisible);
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
              "takeOthersOut": false,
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
