using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Catalog;
using Turbo.Admin.Content.Sections;
using Turbo.Admin.Media;
using Turbo.Catalog.Editing;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Catalog;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Content;
using Turbo.Plugins.Data;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Plugins.Enums.PluginContentOutcome;
using static Turbo.Tests.Catalog.CatalogFixture;

namespace Turbo.Tests.Catalog;

/// <summary>
/// Catalog pages, the pictures they show and the front page in a plugin's content (<c>docs/packs.md</c>), over
/// the real plugin manager, ledger, catalog editor and picture stores: a pack's page is made
/// with its offers under the page it names, the same pack again changes nothing, a newer
/// version changes the page in place wherever staff moved it, a page waits for the furni it
/// sells, and a page goes with its plugin's data, its picture after it, unless staff put pages
/// of their own under it. The front page's featured items are one thing, which open the pack's
/// pages and offers by name.
/// </summary>
public sealed class CatalogPageContentTests
{
    private const string KEY = "throne-pack";
    private const string PAGES = "content/catalog-pages.json";
    private const string FRONT_PAGE = "content/catalog-front-page.json";
    private const string THRONES = "pack_thrones";

    private const string PACK = """
        [
          {
            "name": "pack_thrones",
            "parent": "furniture",
            "title": "Thrones",
            "images": ["pack_header"],
            "texts": ["Sit like a king."],
            "offers": [
              {
                "credits": 25,
                "currency": "activity_points:5",
                "points": 10,
                "products": [{ "furni": "chair" }]
              },
              {
                "name": "pack_poster",
                "credits": 3,
                "products": [{ "type": "Wall", "furni": "poster", "amount": 2 }]
              },
              {
                "name": "pack_badge",
                "credits": 1,
                "canBundle": true,
                "products": [{ "type": "Badge", "param": "PCK1" }]
              }
            ]
          }
        ]
        """;

    private static readonly PlayerId STAFF = new(7);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_packs_page_is_made_with_its_offers_where_it_says_and_the_same_pack_again_changes_nothing()
    {
        using var hotel = new Hotel();

        var first = await hotel.InstallAsync(
            "1.0.0",
            Pages(PACK),
            Picture("pack_header"),
            Icon(THRONES)
        );

        Outcomes(first, CatalogImageContentSection.NAME).Should().Equal(("pack_header", Given));
        Outcomes(first, CatalogPageContentSection.NAME).Should().Equal((THRONES, Given));

        var page = (await hotel.PagesAsync())[THRONES];

        (page.ParentEntityId, page.Localization, page.Layout, page.Display, page.MinRank)
            .Should()
            .Be((FURNITURE, "Thrones", "default_3x3", CatalogPageDisplay.Regular, 1));
        page.ImageData.Should().Equal("pack_header");
        page.TextData.Should().Equal("Sit like a king.");
        // The pack's own icon took the number after the ones the hotel's pages name.
        page.Icon.Should().Be(2);
        hotel.HasIcon(2).Should().BeTrue();
        hotel.HasPicture("pack_header").Should().BeTrue();

        // An offer is named by the furni it gives, priced in the hotel's row of the currency,
        // and a badge is bought one at a time whatever the pack says.
        (await hotel.OffersAsync(page.Id))
            .Should()
            .Equal(
                $"chair 25+10@{DIAMONDS_ROW} gift bundle: Floor {CHAIR} x1",
                $"pack_poster 3+0@ gift bundle: Wall {POSTER} x2",
                "pack_badge 1+0@ gift: Badge PCK1 x1"
            );
        // Nothing is in front of players until staff publish.
        hotel.Editor.UnpublishedChanges.Should().BePositive();

        var again = await hotel.InstallAsync(
            "1.0.1",
            Pages(PACK),
            Picture("pack_header"),
            Icon(THRONES)
        );

        Outcomes(again, CatalogImageContentSection.NAME).Should().Equal(("pack_header", Unchanged));
        Outcomes(again, CatalogPageContentSection.NAME).Should().Equal((THRONES, Unchanged));
        (await hotel.PagesAsync()).Keys.Count(x => x == THRONES).Should().Be(1);
        (await hotel.OffersAsync(page.Id)).Should().HaveCount(3);
    }

    [Fact]
    public async Task A_page_that_names_no_page_the_hotel_has_is_a_tab_or_goes_under_the_page_staff_chose()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync(
            "1.0.0",
            [Pages("""[{ "name": "pack_tab", "parent": "nowhere", "title": "A tab" }]""")],
            "tab-pack"
        );
        await hotel.InstallAsync(
            "1.0.0",
            [Pages("""[{ "name": "pack_chosen", "title": "Chosen" }]""")],
            "chosen-pack",
            new PluginContentOptions(STAFF) { CatalogParentId = CHILD }
        );
        // The page a pack names comes before the one staff chose.
        await hotel.InstallAsync(
            "1.0.0",
            [Pages("""[{ "name": "pack_named", "parent": "secret", "title": "Named" }]""")],
            "named-pack",
            new PluginContentOptions(STAFF) { CatalogParentId = CHILD }
        );

        var gone = await hotel.InstallAsync(
            "1.0.0",
            [Pages("""[{ "name": "pack_lost", "title": "Lost" }]""")],
            "lost-pack",
            new PluginContentOptions(STAFF) { CatalogParentId = 999 }
        );
        var pages = await hotel.PagesAsync();

        pages["pack_tab"].ParentEntityId.Should().Be(ROOT);
        pages["pack_chosen"].ParentEntityId.Should().Be(CHILD);
        pages["pack_named"].ParentEntityId.Should().Be(HIDDEN_PAGE);
        Outcomes(gone, CatalogPageContentSection.NAME).Should().Equal(("pack_lost", Refused));
        Reasons(gone, CatalogPageContentSection.NAME)
            .Should()
            .Equal("The page chosen to put it under is gone.");
        pages.Should().NotContainKey("pack_lost");
    }

    [Fact]
    public async Task A_packs_pages_go_under_each_other_whatever_their_order_and_share_an_icon_that_is_the_same_picture()
    {
        using var hotel = new Hotel();
        const string pack = """
            [
              { "name": "pack_child", "parent": "pack_parent", "title": "Child" },
              { "name": "pack_parent", "parent": "furniture", "title": "Parent" },
              { "name": "pack_habbos", "title": "Habbo's icon", "icon": 42 }
            ]
            """;

        await using var planned = new MemoryStream(
            PluginPackages.Zip(KEY, "1.0.0", [Pages(pack), Icon("pack_child"), Icon("pack_parent")])
        );
        var plan = await hotel.Plugins.PlanInstallAsync(
            planned,
            _ => null,
            new PluginContentOptions(STAFF),
            Ct
        );

        // The plan says what the install does, and makes nothing.
        Outcomes(plan, CatalogPageContentSection.NAME)
            .Should()
            .Equal(("pack_child", Given), ("pack_parent", Given), ("pack_habbos", Given));
        (await hotel.PagesAsync()).Should().NotContainKey("pack_parent");
        hotel.HasIcon(2).Should().BeFalse();

        var report = await hotel.InstallAsync(
            "1.0.0",
            Pages(pack),
            Icon("pack_child"),
            Icon("pack_parent")
        );
        var pages = await hotel.PagesAsync();

        Outcomes(report, CatalogPageContentSection.NAME)
            .Should()
            .Equal(("pack_child", Given), ("pack_parent", Given), ("pack_habbos", Given));
        pages["pack_parent"].ParentEntityId.Should().Be(FURNITURE);
        pages["pack_child"].ParentEntityId.Should().Be(pages["pack_parent"].Id);
        (pages["pack_parent"].Icon, pages["pack_child"].Icon).Should().Be((2, 2));
        hotel.HasIcon(3).Should().BeFalse();
        // One of Habbo's icons is named by its number, which every hotel has it under.
        pages["pack_habbos"].Icon.Should().Be(42);
    }

    [Fact]
    public async Task A_page_waits_for_the_furni_it_sells_and_the_page_under_it_waits_with_it()
    {
        using var hotel = new Hotel();
        const string pack = """
            [
              {
                "name": "pack_thrones",
                "title": "Thrones",
                "offers": [{ "credits": 25, "products": [{ "furni": "pack_throne" }] }]
              },
              {
                "name": "pack_more",
                "parent": "pack_thrones",
                "title": "More",
                "offers": [{ "credits": 5, "products": [{ "furni": "chair" }] }]
              }
            ]
            """;

        var first = await hotel.InstallAsync("1.0.0", Pages(pack));

        Outcomes(first, CatalogPageContentSection.NAME)
            .Should()
            .Equal((THRONES, Waiting), ("pack_more", Waiting));
        SectionOf(first, CatalogPageContentSection.NAME)
            .Items.Select(x => string.Join(',', x.Missing))
            .Should()
            .Equal("furni pack_throne", "furni pack_throne");
        (await hotel.PagesAsync()).Should().NotContainKey(THRONES).And.NotContainKey("pack_more");

        hotel.Catalog.AddDefinition(20, "pack_throne");

        var retried = await hotel.RetryAsync(new PluginContentOptions(STAFF));
        var pages = await hotel.PagesAsync();

        Outcomes(retried, CatalogPageContentSection.NAME)
            .Should()
            .Equal((THRONES, Given), ("pack_more", Given));
        pages[THRONES].ParentEntityId.Should().Be(ROOT);
        pages["pack_more"].ParentEntityId.Should().Be(pages[THRONES].Id);
        (await hotel.OffersAsync(pages[THRONES].Id))
            .Should()
            .Equal("pack_throne 25+0@ gift bundle: Floor 20 x1");
    }

    [Fact]
    public async Task A_newer_pack_changes_the_page_where_staff_moved_it_and_keeps_a_page_staff_changed()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync("1.0.0", Pages(PACK), Picture("pack_header"));

        var page = (await hotel.PagesAsync())[THRONES];
        var chair = (await hotel.OfferIdsAsync(page.Id))["chair"];

        // Where a page sits is staff's: moving it does not make the page theirs.
        (await hotel.Editor.MovePageAsync(STAFF, page.Id, CHILD, 0, Ct)).Saved.Should().BeTrue();

        var updated = await hotel.InstallAsync(
            "1.1.0",
            Pages(
                """
                [
                  {
                    "name": "pack_thrones",
                    "parent": "furniture",
                    "title": "Thrones",
                    "images": ["pack_header"],
                    "texts": ["Sit like a king."],
                    "offers": [
                      {
                        "name": "pack_badge",
                        "credits": 2,
                        "products": [{ "type": "Badge", "param": "PCK1" }]
                      },
                      { "credits": 30, "products": [{ "furni": "chair" }] }
                    ]
                  }
                ]
                """
            ),
            Picture("pack_header")
        );

        Outcomes(updated, CatalogPageContentSection.NAME).Should().Equal((THRONES, Updated));
        (await hotel.PagesAsync())[THRONES].ParentEntityId.Should().Be(CHILD);
        // In the pack's order, the poster gone; the chair is the offer it was, at its new price.
        (await hotel.OffersAsync(page.Id))
            .Should()
            .Equal(
                "pack_badge 2+0@ gift: Badge PCK1 x1",
                $"chair 30+0@ gift bundle: Floor {CHAIR} x1"
            );
        (await hotel.OfferIdsAsync(page.Id))["chair"].Should().Be(chair);

        // What a page says is its plugin's: one staff changed is kept as theirs.
        await hotel.ChangeAsync(THRONES, x => x.Localization = "Staff's thrones");

        var renamed = Pages(
            """
            [
              {
                "name": "pack_thrones",
                "title": "Royal thrones",
                "images": ["pack_header"],
                "offers": [{ "credits": 30, "products": [{ "furni": "chair" }] }]
              }
            ]
            """
        );
        var kept = await hotel.InstallAsync("1.2.0", renamed, Picture("pack_header"));

        Outcomes(kept, CatalogPageContentSection.NAME).Should().Equal((THRONES, Kept));
        (await hotel.PagesAsync())[THRONES].Localization.Should().Be("Staff's thrones");
        (await hotel.OffersAsync(page.Id)).Should().HaveCount(2);

        var replaced = await hotel.RetryAsync(new PluginContentOptions(STAFF, Overwrite: true));
        var now = (await hotel.PagesAsync())[THRONES];

        Outcomes(replaced, CatalogPageContentSection.NAME).Should().Equal((THRONES, Updated));
        (now.Localization, now.ParentEntityId).Should().Be(("Royal thrones", CHILD));
        now.TextData.Should().BeEmpty();
        (await hotel.OffersAsync(page.Id))
            .Should()
            .Equal($"chair 30+0@ gift bundle: Floor {CHAIR} x1");
    }

    [Fact]
    public async Task Published_with_its_pages_when_staff_ask_and_not_otherwise()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync(
            "1.0.0",
            [Pages(PACK), Picture("pack_header")],
            KEY,
            new PluginContentOptions(STAFF) { PublishCatalog = true }
        );

        hotel.Editor.UnpublishedChanges.Should().Be(0);
        hotel.Normal.Current.PagesById.Should().ContainKey((await hotel.PagesAsync())[THRONES].Id);
    }

    [Fact]
    public async Task Deleting_the_plugins_data_takes_its_pages_and_pictures_and_leaves_a_page_staff_put_pages_under()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync("1.0.0", Pages(PACK), Picture("pack_header"), Icon(THRONES));

        var page = (await hotel.PagesAsync())[THRONES];
        var staffs = await hotel.Editor.CreatePageAsync(
            STAFF,
            page.Id,
            new CatalogPageDraft(
                "Staff's own",
                "staffs_own",
                1,
                "default_3x3",
                [],
                [],
                CatalogPageDisplay.Regular
            ),
            Ct
        );

        // The page stays for the page under it, and its picture for the page that shows it.
        (await hotel.PlanAsync()).Should().Equal(("Catalog pictures", 0L), ("Catalog pages", 0L));

        (await hotel.Editor.DeletePageAsync(STAFF, staffs.Id, Ct)).Saved.Should().BeTrue();

        // The picture is free once the page that shows it goes first.
        (await hotel.PlanAsync()).Should().Equal(("Catalog pictures", 1L), ("Catalog pages", 1L));

        var result = await hotel.Plugins.UninstallAsync(
            KEY,
            PluginUninstallMode.DeleteData,
            STAFF,
            Ct
        );

        result!.Ok.Should().BeTrue(result.Message);
        (await hotel.PagesAsync()).Should().NotContainKey(THRONES);
        (await hotel.OffersAsync(page.Id)).Should().BeEmpty();
        hotel.HasPicture("pack_header").Should().BeFalse();
        // What is deleted can't be undone once published: the catalog was kept first.
        (await hotel.BackupsAsync()).Should().Be(1);
        // An icon stays in the library, where another page may name its number.
        hotel.HasIcon(2).Should().BeTrue();
    }

    [Fact]
    public async Task A_page_a_newer_pack_no_longer_has_is_deleted_when_the_install_prunes_and_the_catalog_is_kept_first()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync(
            "1.0.0",
            Pages(
                """
                [
                  {
                    "name": "pack_old",
                    "title": "Old",
                    "offers": [{ "credits": 1, "products": [{ "furni": "chair" }] }]
                  },
                  { "name": "pack_new", "title": "New" }
                ]
                """
            )
        );

        var old = (await hotel.PagesAsync())["pack_old"].Id;
        var stays = await hotel.InstallAsync(
            "1.1.0",
            Pages("""[{ "name": "pack_new", "title": "New" }]""")
        );

        Outcomes(stays, CatalogPageContentSection.NAME)
            .Should()
            .Equal(("pack_new", Unchanged), ("pack_old", Dropped));
        (await hotel.PagesAsync()).Should().ContainKey("pack_old");

        var pruned = await hotel.RetryAsync(new PluginContentOptions(STAFF) { Prune = true });

        Outcomes(pruned, CatalogPageContentSection.NAME)
            .Should()
            .Equal(("pack_new", Unchanged), ("pack_old", Pruned));
        (await hotel.PagesAsync()).Should().NotContainKey("pack_old");
        (await hotel.OffersAsync(old)).Should().BeEmpty();
        (await hotel.BackupsAsync()).Should().Be(1);
        // The hotel holds one page of the plugin's now.
        (await hotel.PlanAsync()).Should().Equal(("Catalog pages", 1L));
    }

    [Fact]
    public async Task A_publish_asked_for_follows_the_pages_an_install_deletes_and_its_front_page()
    {
        using var hotel = new Hotel();
        var publish = new PluginContentOptions(STAFF) { PublishCatalog = true };
        var kept = Pages("""[{ "name": "pack_new", "title": "New" }]""");

        await hotel.InstallAsync(
            "1.0.0",
            [
                Pages(
                    """[{ "name": "pack_old", "title": "Old" }, { "name": "pack_new", "title": "New" }]"""
                ),
            ],
            KEY,
            publish
        );

        var old = (await hotel.PagesAsync())["pack_old"].Id;

        hotel.Normal.Current.PagesById.Should().ContainKey(old);

        var pruned = await hotel.InstallAsync("1.1.0", [kept], KEY, publish with { Prune = true });

        // Nothing was written, and the page went after the section's write: the publish is
        // the install's last step, so players no longer see the page.
        Outcomes(pruned, CatalogPageContentSection.NAME)
            .Should()
            .Equal(("pack_new", Unchanged), ("pack_old", Pruned));
        hotel.Normal.Current.PagesById.Should().NotContainKey(old);
        hotel.Editor.UnpublishedChanges.Should().Be(0);

        // A front page alone is published too, and an install that changes nothing publishes
        // nothing: an edit staff have not published stays theirs to publish.
        var front = FrontPage("""[{ "featured": [{ "title": "New", "page": "pack_new" }] }]""");

        await hotel.InstallAsync("1.2.0", [kept, front], KEY, publish);

        (await hotel.FeaturedAsync()).Should().ContainSingle();
        hotel.Editor.UnpublishedChanges.Should().Be(0);

        var edited = await hotel.Editor.SaveFeaturedItemsAsync(STAFF, [], Ct);

        edited.Saved.Should().BeTrue(edited.Error);

        await hotel.InstallAsync("1.2.1", [kept], KEY, publish);

        hotel.Editor.UnpublishedChanges.Should().BePositive();
    }

    [Fact]
    public async Task The_front_page_features_what_the_pack_names_by_name_and_is_the_hotels_to_keep()
    {
        using var hotel = new Hotel();
        var front = FrontPage(
            """
            [
              {
                "featured": [
                  { "title": "Thrones", "image": "catalogue/thrones.png", "page": "pack_thrones" },
                  { "title": "A chair", "image": "catalogue/chair.png", "page": "pack_thrones", "offer": "chair" },
                  { "title": "A code", "image": "catalogue/code.png", "product": "pack_code", "expires": "2099-01-01T00:00:00Z" }
                ]
              }
            ]
            """
        );

        var first = await hotel.InstallAsync("1.0.0", Pages(PACK), Picture("pack_header"), front);
        var chair = (await hotel.OfferIdsAsync((await hotel.PagesAsync())[THRONES].Id))["chair"];

        Outcomes(first, CatalogFrontPageContentSection.NAME)
            .Should()
            .Equal((CatalogFrontPageContentSection.KEY, Given));
        // An offer is opened by the id it has in this hotel.
        (await hotel.FeaturedAsync())
            .Should()
            .Equal(
                "1 Thrones catalogue/thrones.png Page pack_thrones",
                $"2 A chair catalogue/chair.png Offer {chair}",
                "3 A code catalogue/code.png Product pack_code 2099-01-01"
            );

        var again = await hotel.InstallAsync("1.0.1", Pages(PACK), Picture("pack_header"), front);

        Outcomes(again, CatalogFrontPageContentSection.NAME)
            .Should()
            .Equal((CatalogFrontPageContentSection.KEY, Unchanged));

        // What the hotel has makes a pack that names the offer as this one did.
        var made = JsonNode
            .Parse(
                (
                    await hotel.Content.ExportAsync(
                        [new ContentSelection(CatalogFrontPageContentSection.NAME, null)],
                        Ct
                    )
                )[FRONT_PAGE]
            )!
            .AsArray()
            .Single()!["featured"]!.AsArray();

        made.Select(x => (x!["page"]?.GetValue<string>(), x["offer"]?.GetValue<string>()))
            .Should()
            .Equal((THRONES, null), (THRONES, "chair"), (null, null));

        // Staff set a front page of their own: a newer pack leaves it.
        (
            await hotel.Editor.SaveFeaturedItemsAsync(
                STAFF,
                [
                    new(
                        "Staff's pick",
                        "catalogue/staff.png",
                        CatalogFrontPageItemType.Page,
                        "chairs",
                        null
                    ),
                ],
                Ct
            )
        )
            .Saved.Should()
            .BeTrue();

        var kept = await hotel.InstallAsync(
            "1.1.0",
            Pages(PACK),
            Picture("pack_header"),
            FrontPage(
                """[{ "featured": [{ "title": "New", "image": "", "page": "pack_thrones" }] }]"""
            )
        );

        Outcomes(kept, CatalogFrontPageContentSection.NAME)
            .Should()
            .Equal((CatalogFrontPageContentSection.KEY, Kept));
        (await hotel.FeaturedAsync())
            .Should()
            .Equal("1 Staff's pick catalogue/staff.png Page chairs");

        var refused = await hotel.InstallAsync(
            "1.2.0",
            [
                Pages(PACK),
                Picture("pack_header"),
                FrontPage(
                    """[{ "featured": [{ "title": "No such", "page": "pack_thrones", "offer": "pack_nothing" }] }]"""
                ),
            ],
            KEY,
            new PluginContentOptions(STAFF, Overwrite: true)
        );

        Reasons(refused, CatalogFrontPageContentSection.NAME)
            .Should()
            .Equal("The page pack_thrones sells no offer pack_nothing.");

        // A plan refuses what the install would: the front page has four places.
        var five = string.Join(
            ",",
            Enumerable
                .Range(1, 5)
                .Select(x => $$"""{ "title": "Item {{x}}", "page": "pack_thrones" }""")
        );

        await using var package = new MemoryStream(
            PluginPackages.Zip(
                KEY,
                "1.3.0",
                Pages(PACK),
                Picture("pack_header"),
                FrontPage($$"""[{ "featured": [{{five}}] }]""")
            )
        );
        var plan = await hotel.Plugins.PlanInstallAsync(
            package,
            _ => null,
            new PluginContentOptions(STAFF, Overwrite: true),
            Ct
        );

        Reasons(plan, CatalogFrontPageContentSection.NAME)
            .Should()
            .Equal("The front page shows 4 featured items at most.");
    }

    [Fact]
    public async Task A_front_page_waits_for_the_page_it_opens_follows_it_in_and_goes_with_the_plugins_data()
    {
        using var hotel = new Hotel();

        var first = await hotel.InstallAsync(
            "1.0.0",
            Pages(
                """
                [
                  {
                    "name": "pack_thrones",
                    "title": "Thrones",
                    "offers": [{ "credits": 25, "products": [{ "furni": "pack_throne" }] }]
                  }
                ]
                """
            ),
            FrontPage(
                """[{ "featured": [{ "title": "Thrones", "page": "pack_thrones", "offer": "pack_throne" }] }]"""
            )
        );

        Outcomes(first, CatalogFrontPageContentSection.NAME)
            .Should()
            .Equal((CatalogFrontPageContentSection.KEY, Waiting));
        SectionOf(first, CatalogFrontPageContentSection.NAME)
            .Items.Single()
            .Missing.Should()
            .Equal("catalog page pack_thrones");

        // The furni arrives: the page that waited for it is made, and the front page after it.
        hotel.Catalog.AddDefinition(20, "pack_throne");
        await hotel.Content.ArrivedAsync([ContentNames.Furni("pack_throne")], Ct);

        var page = (await hotel.PagesAsync())[THRONES];
        var throne = (await hotel.OfferIdsAsync(page.Id))["pack_throne"];

        (await hotel.FeaturedAsync()).Should().Equal($"1 Thrones  Offer {throne}");
        (await hotel.PlanAsync()).Should().Equal(("Catalog pages", 1L), ("Catalog front page", 1L));

        var result = await hotel.Plugins.UninstallAsync(
            KEY,
            PluginUninstallMode.DeleteData,
            STAFF,
            Ct
        );

        result!.Ok.Should().BeTrue(result.Message);
        (await hotel.FeaturedAsync()).Should().BeEmpty();
        (await hotel.PagesAsync()).Should().NotContainKey(THRONES);
    }

    [Fact]
    public async Task The_hotels_own_pages_and_pictures_make_a_pack_another_hotel_installs_equal()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync("1.0.0", Pages(PACK), Picture("pack_header"), Icon(THRONES));

        var files = await hotel.Content.ExportAsync(
            [
                new ContentSelection(CatalogImageContentSection.NAME, null),
                new ContentSelection(CatalogPageContentSection.NAME, [THRONES]),
            ],
            Ct
        );

        files
            .Keys.Should()
            .BeEquivalentTo(
                "content/catalog-images/pack_header.gif",
                PAGES,
                "content/catalog-pages/pack_thrones/icon.png"
            );
        files["content/catalog-pages/pack_thrones/icon.png"].Should().Equal(Png());

        var made = JsonNode.Parse(files[PAGES])!.AsArray().Single()!;

        // The number an icon of the hotel's own has is no other hotel's: the file says it.
        made["parent"]!.GetValue<string>().Should().Be("furniture");
        made["icon"].Should().BeNull();
        made["iconHash"].Should().BeNull();
        made["offers"]![0]!["currency"]!.GetValue<string>().Should().Be("activity_points:5");
        made["offers"]![0]!["products"]![0]!["furni"]!.GetValue<string>().Should().Be("chair");

        using var other = new Hotel();
        (string Name, byte[] Data)[] exported = [.. files.Select(x => (x.Key, x.Value))];

        var there = await other.InstallAsync("1.0.0", exported);

        Outcomes(there, CatalogImageContentSection.NAME).Should().Equal(("pack_header", Given));
        Outcomes(there, CatalogPageContentSection.NAME).Should().Equal((THRONES, Given));
        (await other.OffersAsync((await other.PagesAsync())[THRONES].Id))
            .Should()
            .Equal(await hotel.OffersAsync((await hotel.PagesAsync())[THRONES].Id));

        // On the hotel it was made from, another plugin with the same files finds all of it.
        var here = await hotel.InstallAsync("1.0.0", exported, "exported");

        Outcomes(here, CatalogImageContentSection.NAME).Should().Equal(("pack_header", Adopted));
        Outcomes(here, CatalogPageContentSection.NAME).Should().Equal((THRONES, Adopted));
    }

    [Fact]
    public async Task What_a_pack_writes_wrongly_is_a_fault_or_refused_and_the_rest_installs()
    {
        using var hotel = new Hotel();

        hotel.HabboHasPicture("habbo_header");

        var report = await hotel.InstallAsync(
            "1.0.0",
            [
                Pages(
                    """
                    [
                      { "title": "Nameless" },
                      { "name": "pack_typo", "titel": "Typo" },
                      {
                        "name": "pack_money",
                        "title": "Money",
                        "offers": [
                          {
                            "credits": 1,
                            "currency": "gold",
                            "points": 5,
                            "products": [{ "furni": "chair" }]
                          }
                        ]
                      },
                      {
                        "name": "pack_club",
                        "title": "Club",
                        "offers": [
                          {
                            "credits": 1,
                            "products": [
                              { "type": "HabboClub", "subscription": "HabboClub", "days": 31 }
                            ]
                          }
                        ]
                      },
                      { "name": "pack_under", "parent": "pack_club", "title": "Under" },
                      { "name": "pack bad name", "title": "Bad" },
                      { "name": "pack_fine", "title": "Fine" }
                    ]
                    """
                ),
                Picture("pack_header"),
                Picture("habbo_header"),
                ("content/catalog-images/pack_fake.gif", "not a picture"u8.ToArray()),
                ("content/catalog-images/pack_notes.txt", "notes"u8.ToArray()),
            ],
            KEY,
            new PluginContentOptions(STAFF, Overwrite: true)
        );

        Outcomes(report, CatalogPageContentSection.NAME)
            .Should()
            .Equal(
                ("pack_club", Refused),
                ("pack_under", Refused),
                ("pack bad name", Refused),
                ("pack_fine", Given)
            );
        Reasons(report, CatalogPageContentSection.NAME)
            .Should()
            .Equal(
                "An offer that gives no furni first needs a name.",
                "The page it goes under, pack_club, was refused.",
                "The page's name is letters, digits, _ and - only."
            );
        Faults(report, CatalogPageContentSection.NAME).Should().Equal("item 1", "item 2", "item 3");
        // Habbo's picture is never a plugin's, whatever staff asked to be replaced.
        Outcomes(report, CatalogImageContentSection.NAME)
            .Should()
            .Equal(("habbo_header", Refused), ("pack_fake", Refused), ("pack_header", Given));
        Reasons(report, CatalogImageContentSection.NAME)
            .Should()
            .Equal(
                "It is Habbo's picture: a plugin adds pictures and never replaces Habbo's.",
                "pack_fake.gif is not a GIF or a PNG."
            );
        Faults(report, CatalogImageContentSection.NAME).Should().Equal("pack_notes.txt");
        hotel.PictureOf("habbo_header").Should().Equal("GIF89a-habbo"u8.ToArray());
        (await hotel.PagesAsync())
            .Keys.Where(x => x.StartsWith("pack", StringComparison.Ordinal))
            .Should()
            .Equal("pack_fine");
    }

    private static (string Name, byte[] Data) Pages(string items) =>
        (PAGES, Encoding.UTF8.GetBytes(items));

    private static (string Name, byte[] Data) FrontPage(string items) =>
        (FRONT_PAGE, Encoding.UTF8.GetBytes(items));

    private static (string Name, byte[] Data) Picture(string name) =>
        ($"content/catalog-images/{name}.gif", Encoding.UTF8.GetBytes($"GIF89a-{name}-pack"));

    private static (string Name, byte[] Data) Icon(string page) =>
        ($"content/catalog-pages/{page}/icon.png", Png());

    /// <summary>The start of a PNG: its signature and the header saying its size.</summary>
    private static byte[] Png()
    {
        var png = new byte[33];

        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 }.CopyTo(png, 0);
        "IHDR"u8.CopyTo(png.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), 16);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), 16);

        return png;
    }

    private static PluginContentSectionReport SectionOf(PluginActionResult result, string name) =>
        result.Content!.Sections.Single(x => x.Section == name);

    private static (string Key, PluginContentOutcome Outcome)[] Outcomes(
        PluginActionResult result,
        string section
    ) => [.. SectionOf(result, section).Items.Select(x => (x.Key, x.Outcome))];

    /// <summary>Why each item the section refused was.</summary>
    private static string[] Reasons(PluginActionResult result, string section) =>
        [
            .. SectionOf(result, section)
                .Items.Where(x => x.Outcome == Refused)
                .Select(x => x.Reason)
                .OfType<string>(),
        ];

    private static string[] Faults(PluginActionResult result, string section) =>
        [.. SectionOf(result, section).Faults.Select(x => x.Item)];

    /// <summary>
    /// A hotel whose catalog editor, picture stores and plugin system are the real ones, over
    /// the small catalog of <see cref="CatalogFixture"/>, an asset folder and a plugins folder
    /// of its own.
    /// </summary>
    private sealed class Hotel : IDisposable
    {
        private readonly AssetFolder _assets;
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "turbo-catalog-content-" + Guid.NewGuid().ToString("N")
        );

        // SQLite generates no ids for rows inserted whole.
        private int _lastId = 1000;

        public Hotel()
        {
            Directory.CreateDirectory(_folder);
            Catalog.Fakes.Handlers["GetOnlinePlayerIds"] = _ => (IReadOnlyCollection<PlayerId>)[];
            Normal = Catalog.NormalProvider();
            Editor = new CatalogEditService(
                Catalog.Db,
                Catalog.Definitions,
                Normal,
                Catalog.BuildersClubProvider(),
                Catalog.Fakes.Create<ISessionGateway>(),
                Catalog.Fakes.Create<IGrainFactory>(),
                NullLogger<ICatalogEditService>.Instance
            );
            _assets = new AssetFolder(Catalog.Db);

            var images = new AdminCatalogImages(
                Catalog.Db,
                _assets.Store,
                TimeProvider.System,
                NullLogger<AdminCatalogImages>.Instance
            );
            var media = new MediaLibrary(
                Catalog.Db,
                _assets.Store,
                TimeProvider.System,
                NullLogger<MediaLibrary>.Instance
            );
            var ledger = new PluginContentLedger(Catalog.Db);
            var host = new ServiceCollection()
                .AddSingleton<IContentSection>(
                    new CatalogImageContentSection(images, _assets.Store)
                )
                .AddSingleton<IContentSection>(
                    new CatalogPageContentSection(
                        Editor,
                        new CatalogPageContentRows(Catalog.Db, Catalog.Definitions, media),
                        media,
                        _assets.Store,
                        Catalog.Definitions
                    )
                )
                .AddSingleton<IContentSection>(
                    new CatalogFrontPageContentSection(Editor, Catalog.Db)
                )
                .AddSingleton(sp => new PluginContent(
                    sp,
                    ledger,
                    NullLogger<PluginContent>.Instance
                ))
                .AddSingleton(sp => new PluginManager(
                    sp,
                    new AssemblyProcessor([]),
                    Options.Create(
                        new PluginConfig { PluginFolderPath = _folder, UploadEnabled = true }
                    ),
                    NullLogger<PluginManager>.Instance
                ))
                .BuildServiceProvider();
            var tables = new PluginTables(
                Catalog.Db,
                TestDatabaseDump.Create(),
                NullLogger<PluginTables>.Instance
            );

            Content = host.GetRequiredService<PluginContent>();
            Plugins = new PluginAdministration(
                host.GetRequiredService<PluginManager>(),
                tables,
                [
                    tables,
                    new PluginContentData(Content, ledger, NullLogger<PluginContentData>.Instance),
                ],
                NullLogger<PluginAdministration>.Instance,
                Content
            );
        }

        public CatalogFixture Catalog { get; } = new();

        public CatalogEditService Editor { get; }

        public Turbo.Catalog.Providers.CatalogSnapshotProvider<Turbo.Primitives.Catalog.Tags.NormalCatalog> Normal { get; }

        public PluginContent Content { get; }

        public PluginAdministration Plugins { get; }

        public void Dispose()
        {
            _assets.Dispose();
            Catalog.Dispose();

            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }

        /// <summary>Staff install the plugin at a version, its content these files.</summary>
        public Task<PluginActionResult> InstallAsync(
            string version,
            params (string Name, byte[] Data)[] files
        ) => InstallAsync(version, files, KEY);

        public async Task<PluginActionResult> InstallAsync(
            string version,
            (string Name, byte[] Data)[] files,
            string key,
            PluginContentOptions? options = null
        )
        {
            await using var package = new MemoryStream(PluginPackages.Zip(key, version, files));
            var result = await Plugins.InstallAsync(
                package,
                _ => null,
                options ?? new PluginContentOptions(STAFF),
                Ct
            );

            result.Ok.Should().BeTrue(result.Message);

            return result;
        }

        /// <summary>Staff install the content of the plugin as it lies in its folder again, as asked.</summary>
        public async Task<PluginActionResult> RetryAsync(PluginContentOptions options)
        {
            var result = (
                await Plugins.InstallContentAsync(KEY, _ => null, options, dryRun: false, Ct)
            )!;

            result.Ok.Should().BeTrue(result.Message);

            return result;
        }

        /// <summary>How many rows of each section deleting the plugin's data would take.</summary>
        public async Task<(string Name, long Count)[]> PlanAsync() =>
            [
                .. (await Plugins.PlanUninstallAsync(KEY, Ct))!
                    .Data.Where(x => x.Kind == PluginDataKind.Content)
                    .Select(x => (x.Name, x.Count)),
            ];

        /// <summary>A catalog picture of Habbo's, as a sync brought it.</summary>
        public void HabboHasPicture(string name)
        {
            var file = AdminCatalogImages.FileOf(name);
            var path = _assets.Store.FullPathOf(AssetBundleKind.CatalogImage, file);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, "GIF89a-habbo"u8.ToArray());
            Catalog.Db.Insert(
                new AssetBundleEntity
                {
                    Id = ++_lastId,
                    Kind = AssetBundleKind.CatalogImage,
                    Name = file,
                    Source = AssetBundleSource.Habbo,
                    Hash = _assets.Store.HashOf("GIF89a-habbo"u8.ToArray()),
                }
            );
        }

        /// <summary>Staff change a page, as an edit on the Catalog page does.</summary>
        public async Task ChangeAsync(string name, Action<CatalogPageEntity> change)
        {
            await using var db = await Catalog.Db.CreateDbContextAsync(Ct);

            change(await db.CatalogPages.SingleAsync(x => x.Name == name, Ct));
            await db.SaveChangesAsync(Ct);
        }

        /// <summary>The saved pages as they are now, by their internal name.</summary>
        public async Task<Dictionary<string, CatalogPageEntity>> PagesAsync()
        {
            await using var db = await Catalog.Db.CreateDbContextAsync(Ct);

            return await db
                .CatalogPages.AsNoTracking()
                .Where(x => x.Name != null)
                .ToDictionaryAsync(x => x.Name!, Ct);
        }

        /// <summary>A page's offers in their order, each in a line: its name, prices and currency row, what a buyer may do, and what it gives.</summary>
        public async Task<List<string>> OffersAsync(int pageId)
        {
            await using var db = await Catalog.Db.CreateDbContextAsync(Ct);

            var offers = await db
                .CatalogOffers.AsNoTracking()
                .Include(x => x.Products)
                .Where(x => x.CatalogPageEntityId == pageId)
                .OrderBy(x => x.SortOrder)
                .ThenBy(x => x.Id)
                .ToListAsync(Ct);

            return
            [
                .. offers.Select(x =>
                    $"{x.LocalizationId} {x.CostCredits}+{x.CostCurrency}@{x.CurrencyTypeId}"
                    + (x.CanGift ? " gift" : string.Empty)
                    + (x.CanBundle ? " bundle" : string.Empty)
                    + ": "
                    + string.Join(
                        ", ",
                        x.Products!.OrderBy(p => p.Id)
                            .Select(p =>
                                $"{p.ProductType} {(p.ProductType is ProductType.Floor or ProductType.Wall ? p.FurnitureDefinitionEntityId : p.ExtraParam)} x{p.Quantity}"
                            )
                    )
                ),
            ];
        }

        /// <summary>The id of each offer on a page, by its name.</summary>
        public async Task<Dictionary<string, int>> OfferIdsAsync(int pageId)
        {
            await using var db = await Catalog.Db.CreateDbContextAsync(Ct);

            return await db
                .CatalogOffers.AsNoTracking()
                .Where(x => x.CatalogPageEntityId == pageId)
                .ToDictionaryAsync(x => x.LocalizationId, x => x.Id, Ct);
        }

        /// <summary>The front page's featured items in their order, each in a line: its place, title, picture, what it opens and the day it ends.</summary>
        public async Task<List<string>> FeaturedAsync()
        {
            await using var db = await Catalog.Db.CreateDbContextAsync(Ct);

            return
            [
                .. (
                    await db
                        .CatalogFeaturedItems.AsNoTracking()
                        .OrderBy(x => x.Position)
                        .ToListAsync(Ct)
                ).Select(x =>
                    $"{x.Position} {x.Title} {x.Image} {x.Type} {x.Value}"
                    + (x.ExpiresAt is { } ends ? $" {ends:yyyy-MM-dd}" : string.Empty)
                ),
            ];
        }

        /// <summary>How many backups of the catalog the hotel keeps.</summary>
        public async Task<int> BackupsAsync()
        {
            await using var db = await Catalog.Db.CreateDbContextAsync(Ct);

            return await db.CatalogBackups.CountAsync(Ct);
        }

        public bool HasPicture(string name) =>
            File.Exists(
                _assets.Store.FullPathOf(
                    AssetBundleKind.CatalogImage,
                    AdminCatalogImages.FileOf(name)
                )
            );

        public byte[] PictureOf(string name) =>
            File.ReadAllBytes(
                _assets.Store.FullPathOf(
                    AssetBundleKind.CatalogImage,
                    AdminCatalogImages.FileOf(name)
                )
            );

        public bool HasIcon(int number) =>
            File.Exists(
                _assets.Store.FullPathOf(AssetBundleKind.CatalogIcon, $"icon_{number}.png")
            );
    }
}
