using System.Buffers.Binary;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Media;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Entities.Hotel;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Media;

/// <summary>
/// The media library as staff search it: one index over the asset folder's image library and
/// pictures, each image with the places that show it, uploads kept where a publish sends them,
/// and an image anything shows kept from deletion (the r60 brief's proof cases).
/// </summary>
public sealed class MediaLibraryTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly AssetFolder _folder;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public MediaLibraryTests()
    {
        _folder = new AssetFolder(_db);
    }

    public void Dispose()
    {
        _folder.Dispose();
        _db.Dispose();
    }

    private MediaLibrary Library =>
        new(_db, _folder.Store, TimeProvider.System, NullLogger<MediaLibrary>.Instance);

    private static byte[] Png(int width, int height)
    {
        var data = new byte[33];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        signature.CopyTo(data, 0);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(8), 13);
        "IHDR"u8.CopyTo(data.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20), height);

        return data;
    }

    private void Library_(string path, byte[] data)
    {
        var full = Path.Combine(_folder.Store.Root, "c_images", path);

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, data);
    }

    private void ShowOnArticleAndNotice()
    {
        _db.Insert(
            new PromoArticleEntity
            {
                Title = "Summer is here",
                BodyText = "",
                ButtonText = "",
                LinkContent = "",
                ImageUrl = "web_promo/summer.png",
            }
        );
        _db.Insert(
            new GamedataVariableEntity
            {
                Key = "notifications.new_feature.image.summer",
                Value = "\"https://images.example.com/c_images/web_promo/summer.png\"",
            }
        );
    }

    [Fact]
    public async Task Search_FindsALibraryPictureInItsFolder_WithTheNoticeAndArticleShowingIt()
    {
        Library_("web_promo/summer.png", Png(160, 120));
        Library_("web_promo/winter.png", Png(1, 1));
        ShowOnArticleAndNotice();

        var found = await Library.SearchAsync(new MediaQuery("summer"), Ct);
        var image = await Library.GetAsync(found.Items.Single().Id, Ct);

        found.Total.Should().Be(1);
        image!.Id.Should().Be("library:web_promo/summer.png");
        image.Kind.Should().Be("promo");
        image.Source.Should().Be(MediaLibrary.SOURCE_LIBRARY);
        image.Values.Relative.Should().Be("web_promo/summer.png");
        (image.Width, image.Height).Should().Be((160, 120));
        image
            .UsedOn!.Select(x => (x.Area, x.Title))
            .Should()
            .BeEquivalentTo([("notice", "summer"), ("hotel-view", "Summer is here")]);
        (await Library.SearchAsync(new MediaQuery(Used: "unused"), Ct))
            .Items.Select(x => x.Path)
            .Should()
            .Equal("web_promo/winter.png");
    }

    [Fact]
    public async Task Search_CountsARoomsBackgroundAsAUse_SoItsPictureIsKept()
    {
        using var world = new FurnitureWorld();
        using var folder = new AssetFolder(world.Db);
        var library = new MediaLibrary(
            world.Db,
            folder.Store,
            TimeProvider.System,
            NullLogger<MediaLibrary>.Instance
        );

        world.AddPlayer(1, "owner");
        world.AddRoom(5, 1);
        world.AddDefinition(1, "ads_background", RoomBrandingFurniture.LOGIC_NAME);
        world.AddFurni(
            1,
            1,
            1,
            5,
            extraData: """{"stuff":{"Data":{"state":"1","imageUrl":"https://assets.example/c_images/ads_bg/sky.png"}}}"""
        );
        await folder.Store.WriteAsync(
            AssetBundleKind.LibraryImage,
            "ads_bg/sky.png",
            Png(1, 1),
            Ct
        );

        var image = await library.GetAsync("library:ads_bg/sky.png", Ct);

        image!
            .UsedOn!.Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(
                new
                {
                    Area = "room",
                    Id = "5",
                    Field = "ads_background",
                    Link = "/rooms/5",
                }
            );
    }

    [Fact]
    public async Task Search_LeavesBadgesToTheLibrarysOwnTab()
    {
        // Badges are listed on Gamedata > Library > Badges, a page at a time from their records.
        var badge = _folder.Store.FullPathOf(AssetBundleKind.Badge, "ACH_Login1.gif");

        Directory.CreateDirectory(Path.GetDirectoryName(badge)!);
        await File.WriteAllBytesAsync(badge, [.. "GIF89a"u8, 1, 0, 1, 0, 0, 0, 0, 0x3B], Ct);
        Library_("web_promo/summer.png", Png(1, 1));

        var found = await Library.SearchAsync(new MediaQuery(), Ct);

        found.Items.Select(x => x.Id).Should().Equal("library:web_promo/summer.png");
        found.Facets.Kinds.Keys.Should().Equal("promo");
        (await Library.GetAsync("badge:ACH_Login1.gif", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Search_LeavesFurnitureIconsOut()
    {
        // A publish draws them from each furniture's bundle; no image field names one.
        var icon = _folder.Store.FullPathOf(AssetBundleKind.FurniIcon, "throne_icon.png");

        Directory.CreateDirectory(Path.GetDirectoryName(icon)!);
        await File.WriteAllBytesAsync(icon, Png(1, 1), Ct);
        Library_("web_promo/summer.png", Png(1, 1));

        var found = await Library.SearchAsync(new MediaQuery(), Ct);

        found.Items.Select(x => x.Id).Should().Equal("library:web_promo/summer.png");
        found.Facets.Kinds.Keys.Should().Equal("promo");
        (await Library.GetAsync("furni-icon:throne_icon.png", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Search_WithoutTheCatalog_LeavesItsPicturesAndIconsToTheCatalogsOwnPage()
    {
        // The picker still finds them for a catalog page's fields; the media library page asks without.
        foreach (
            var (kind, name) in new[]
            {
                (AssetBundleKind.CatalogImage, "catalog_header.gif"),
                (AssetBundleKind.CatalogIcon, "icon_12.png"),
            }
        )
        {
            var path = _folder.Store.FullPathOf(kind, name);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, Png(1, 1), Ct);
        }

        Library_("web_promo/summer.png", Png(1, 1));

        var all = await Library.SearchAsync(new MediaQuery(), Ct);
        var without = await Library.SearchAsync(new MediaQuery(Catalog: false), Ct);

        all.Items.Select(x => x.Id)
            .Should()
            .BeEquivalentTo(
                "catalog:catalog_header.gif",
                "catalog-icon:icon_12.png",
                "library:web_promo/summer.png"
            );
        without.Items.Select(x => x.Id).Should().Equal("library:web_promo/summer.png");
        without.Total.Should().Be(1);
        without.Facets.Kinds.Keys.Should().Equal("promo");
    }

    [Fact]
    public async Task CatalogIcons_AreKeptByNumber_AndChangedOnlyThroughTheCatalogsOwnMethods()
    {
        var player = PlayerId.Parse(1);
        var first = await Library.UploadCatalogIconAsync(900, Png(1, 1), player, Ct);
        var second = await Library.UploadCatalogIconAsync(20, Png(1, 1), player, Ct);
        var notPng = await Library.UploadCatalogIconAsync(
            7,
            [.. "GIF89a"u8, 1, 0, 1, 0, 0, 0, 0, 0x3B],
            player,
            Ct
        );

        (first.Icon!.Id, first.Icon.Values.CatalogIcon)
            .Should()
            .Be(("catalog-icon:icon_900.png", 900));
        second.Icon!.Id.Should().Be(MediaLibrary.CatalogIconId(20));
        notPng.Icon.Should().BeNull();
        notPng.Error.Should().Contain("name it .gif");
        // Listed by number, not letter by letter.
        (await Library.SearchAsync(new MediaQuery(Kind: MediaLibrary.KIND_CATALOG_ICON), Ct))
            .Items.Select(x => x.Name)
            .Should()
            .Equal("icon_20.png", "icon_900.png");

        // The media library's own delete leaves the catalog's files to the catalog.
        var refused = await Library.DeleteAsync(MediaLibrary.CatalogIconId(900), player, Ct);

        refused.Error.Should().Contain("Catalog > Images");
        File.Exists(_folder.Store.FullPathOf(AssetBundleKind.CatalogIcon, "icon_900.png"))
            .Should()
            .BeTrue();

        (await Library.DeleteCatalogIconAsync(900, player, Ct)).Error.Should().BeNull();
        File.Exists(_folder.Store.FullPathOf(AssetBundleKind.CatalogIcon, "icon_900.png"))
            .Should()
            .BeFalse();
    }

    [Fact]
    public async Task Upload_KeepsEachImageRecordedForAPublish_AndRefusesTheRestWithWhy()
    {
        var result = await Library.UploadAsync(
            [
                ("a.png", Png(2, 2)),
                ("b.png", Png(3, 3)),
                ("c.png", Png(4, 4)),
                ("notes.png", "hello"u8.ToArray()),
                ("gif.png", [.. "GIF89a"u8, 1, 0, 1, 0, 0, 0, 0, 0x3B]),
            ],
            "web_promo",
            PlayerId.Parse(1),
            Ct
        );
        var escape = await Library.UploadAsync(
            [("x.png", Png(1, 1))],
            "../../outside",
            PlayerId.Parse(1),
            Ct
        );

        result
            .Items.Select(x => x.Id)
            .Should()
            .Equal("library:web_promo/a.png", "library:web_promo/b.png", "library:web_promo/c.png");
        result.Refused.Select(x => x.File).Should().Equal("notes.png", "gif.png");
        result.Refused[1].Why.Should().Contain("name it .gif");
        escape.Items.Should().BeEmpty();
        escape.Refused.Should().ContainSingle().Which.Why.Should().Contain("can't be a path");
        (await Library.SearchAsync(new MediaQuery("web_promo", Source: "upload"), Ct))
            .Total.Should()
            .Be(3);
        (await _folder.Store.ListFilesAsync(Ct))
            .Select(x => x.Path)
            .Should()
            .Equal(
                "c_images/web_promo/a.png",
                "c_images/web_promo/b.png",
                "c_images/web_promo/c.png"
            );
    }

    [Theory]
    [InlineData("catalogue", "promo.png", "Catalog > Images")]
    [InlineData("catalogue", "icon_7.png", "Catalog > Images")]
    [InlineData("album1584", "ADM.gif", "badge")]
    public async Task Upload_LeavesTheFoldersOfTheCatalogAndTheBadgesToTheirOwnPages(
        string folder,
        string file,
        string why
    )
    {
        byte[] gif = [.. "GIF89a"u8, 1, 0, 1, 0, 0, 0, 0, 0x3B];

        var result = await Library.UploadAsync(
            [(file, file.EndsWith(".gif", StringComparison.Ordinal) ? gif : Png(1, 1))],
            folder,
            PlayerId.Parse(1),
            Ct
        );

        result.Items.Should().BeEmpty();
        result.Refused.Should().ContainSingle().Which.Why.Should().Contain(why);
        // A PNG beside the badges is a notice's picture, and the library's.
        (await Library.UploadAsync([("NO2.png", Png(1, 1))], "album1584", PlayerId.Parse(1), Ct))
            .Items.Should()
            .ContainSingle();
    }

    [Fact]
    public async Task Search_GivesACatalogPicturesPathInTheLibrary_AndItsPageNameOnlyWhenAPageCanShowIt()
    {
        Library_("catalogue/header.gif", [.. "GIF89a"u8, 1, 0, 1, 0, 0, 0, 0, 0x3B]);
        Library_("catalogue/feature.png", Png(1, 1));
        Library_("habbicons/abc/habbicons.json", "{}"u8.ToArray());

        var found = await Library.SearchAsync(new MediaQuery(), Ct);

        // The client puts .gif after the name a page gives, so a page can show no PNG.
        found
            .Items.Select(x => (x.Id, x.Values.Relative, x.Values.CatalogPicture))
            .Should()
            .BeEquivalentTo([
                ("catalog:feature.png", "catalogue/feature.png", null),
                ("catalog:header.gif", "catalogue/header.gif", "header"),
            ]);
    }

    [Fact]
    public async Task Delete_IsRefusedWhileAnythingShowsTheImage_WithWhatShowsIt()
    {
        Library_("web_promo/summer.png", Png(1, 1));
        ShowOnArticleAndNotice();
        Library_("web_promo/unused.png", Png(1, 1));

        var refused = await Library.DeleteAsync(
            "library:web_promo/summer.png",
            PlayerId.Parse(1),
            Ct
        );
        var done = await Library.DeleteAsync("library:web_promo/unused.png", PlayerId.Parse(1), Ct);

        refused.Error.Should().NotBeNull();
        refused.UsedOn!.Select(x => x.Area).Should().BeEquivalentTo(["notice", "hotel-view"]);
        File.Exists(Path.Combine(_folder.Store.Root, "c_images/web_promo/summer.png"))
            .Should()
            .BeTrue();
        done.Error.Should().BeNull();
        File.Exists(Path.Combine(_folder.Store.Root, "c_images/web_promo/unused.png"))
            .Should()
            .BeFalse();
    }

    [Fact]
    public async Task Edit_TagsAnImageItIsFoundBy_AndRenamesItInItsFolder()
    {
        Library_("web_promo/x1.png", Png(1, 1));

        var edited = await Library.EditAsync(
            "library:web_promo/x1.png",
            new MediaEditRequest("beach.png", ["Holiday", "sun"]),
            PlayerId.Parse(1),
            Ct
        );

        edited.Image!.Id.Should().Be("library:web_promo/beach.png");
        (await Library.SearchAsync(new MediaQuery("holiday"), Ct))
            .Items.Select(x => (x.Path, string.Join(',', x.Tags)))
            .Should()
            .Equal(("web_promo/beach.png", "holiday,sun"));
    }
}
