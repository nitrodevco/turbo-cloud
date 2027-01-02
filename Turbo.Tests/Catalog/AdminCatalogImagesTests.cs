using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Admin.Assets;
using Turbo.Admin.Catalog;
using Turbo.Admin.Media;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Tests.Catalog.CatalogFixture;

namespace Turbo.Tests.Catalog;

/// <summary>
/// The catalog's pictures as the editor's Images tab and picture picker see them: the files under
/// <c>c_images/catalogue</c> with the pages that show each, the names pages give that have no file,
/// and an uploaded GIF or PNG kept as the <c>&lt;name&gt;.gif</c> the client asks for.
/// </summary>
public sealed class AdminCatalogImagesTests : IDisposable
{
    private static readonly byte[] Gif = [.. "GIF89a"u8, 1, 0, 1, 0, 0, 0, 0, 0x3B];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0];

    private readonly SqliteDb _db = new();
    private readonly AssetFolder _folder;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AdminCatalogImagesTests()
    {
        _folder = new AssetFolder(_db);

        var header = Page(2, null, "Furniture");
        header.ImageData = ["catalog_header_furni", " ", "teaser_sofa.gif"];
        _db.Insert(header);

        var other = Page(3, null, "Rares");
        other.ImageData = ["catalog_header_furni"];
        _db.Insert(other);
    }

    public void Dispose()
    {
        _folder.Dispose();
        _db.Dispose();
    }

    private AdminCatalogImages Images =>
        new(_db, _folder.Store, NullLogger<AdminCatalogImages>.Instance);

    /// <summary>A picture brought in as the Import page does: under the name a page gives, as the .gif the client asks for.</summary>
    private Task PutAsync(string name, byte[] data) =>
        new AssetFiles(
            _db,
            _folder.Store,
            TimeProvider.System,
            NullLogger<AssetFiles>.Instance
        ).KeepAtAsync($"c_images/catalogue/{name}.gif", data, false, PlayerId.Parse(1), Ct);

    [Fact]
    public async Task Upload_KeepsTheGifTheClientAsksFor_WithThePagesThatShowIt()
    {
        await PutAsync("catalog_header_furni", Gif);

        var item = (await Images.ListAsync("header_furni", null, 0, 50, Ct))!.Items.Single();

        item.Name.Should().Be("catalog_header_furni");
        item.File.Should().Be("catalog_header_furni.gif");
        item.Size.Should().Be(Gif.Length);
        item.Pages.Select(x => x.Title).Should().Equal("Furniture", "Rares");
        (
            await File.ReadAllBytesAsync(
                Path.Combine(_folder.Store.Root, "c_images/catalogue/catalog_header_furni.gif"),
                Ct
            )
        )
            .Should()
            .Equal(Gif);
        Images.FilePathOf("catalog_header_furni").Should().NotBeNull();
    }

    [Fact]
    public async Task Upload_KeepsAPngUnderTheGifName()
    {
        await PutAsync("event_banner", Png);

        var item = (await Images.ListAsync(null, null, 0, 50, Ct))!.Items.Single();

        item.File.Should().Be("event_banner.gif");
        item.Pages.Should().BeEmpty();
        AdminCatalogImages
            .ContentTypeOf(await File.ReadAllBytesAsync(Images.FilePathOf("event_banner")!, Ct))
            .Should()
            .Be("image/png");
    }

    [Fact]
    public async Task Upload_RefusesWhatIsNotAPicture_AndANameWithAPath()
    {
        var notPicture = () => PutAsync("x", "hello"u8.ToArray());
        var withPath = () => PutAsync("../../../escape", Gif);

        await notPicture
            .Should()
            .ThrowAsync<ArgumentException>()
            .WithMessage("*not a GIF or a PNG*");
        await withPath
            .Should()
            .ThrowAsync<ArgumentException>()
            .WithMessage("*can't be a file's name*");
        Directory.Exists(Path.Combine(_folder.Store.Root, "c_images/catalogue")).Should().BeFalse();
    }

    [Fact]
    public async Task List_IsThePicturesInTheFolder_HoweverTheyGotThere()
    {
        await PutAsync("unused_one", Gif);
        var folder = Path.Combine(_folder.Store.Root, "c_images/catalogue");
        await File.WriteAllBytesAsync(Path.Combine(folder, "catalog_header_furni.gif"), Gif, Ct);
        await File.WriteAllBytesAsync(Path.Combine(folder, "hand_placed.png"), Png, Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "notes.txt"), "not a picture", Ct);
        // Recorded with no file (Habbo had none): not a picture the folder holds.
        _db.Insert(
            new AssetBundleEntity
            {
                Kind = AssetBundleKind.CatalogImage,
                Name = "teaser_sofa.gif",
                Source = AssetBundleSource.Habbo,
                Error = "Habbo has no such file.",
            }
        );

        var all = await Images.ListAsync(null, null, 0, 50, Ct);
        var unused = await Images.ListAsync(null, "unused", 0, 50, Ct);
        var found = await Images.ListAsync("HEADER", null, 0, 50, Ct);

        all!
            .Items.Select(x => (x.Name, x.Size, x.Pages.Length))
            .Should()
            .Equal(
                ("catalog_header_furni", Gif.Length, 2),
                ("hand_placed.png", Png.Length, 0),
                ("unused_one", Gif.Length, 0)
            );
        unused!.Items.Select(x => x.Name).Should().Equal("hand_placed.png", "unused_one");
        found!.Items.Select(x => x.Name).Should().Equal("catalog_header_furni");
        (await Images.ListAsync(null, "missing", 0, 50, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task List_KeepsWhatTheFrontPageShowsOutOfTheUnused_AndSaysWhatShowsIt()
    {
        // The folder is the client's image library's: a featured item's promo is in it too.
        await PutAsync("unused_one", Gif);
        await PutAsync("feature_xmas", Gif);
        _db.Insert(
            new CatalogFeaturedItemEntity
            {
                Id = 1,
                Position = 1,
                Title = "Christmas shop",
                Image = "catalogue/feature_xmas.gif",
                Type = CatalogFrontPageItemType.Page,
                Value = "furniture",
            }
        );

        var images = new AdminCatalogImages(
            _db,
            _folder.Store,
            NullLogger<AdminCatalogImages>.Instance,
            new MediaLibrary(
                _db,
                _folder.Store,
                TimeProvider.System,
                NullLogger<MediaLibrary>.Instance
            )
        );
        var all = await images.ListAsync(null, null, 0, 50, Ct);
        var unused = await images.ListAsync(null, "unused", 0, 50, Ct);

        all!
            .Items.Single(x => x.Name == "feature_xmas")
            .Elsewhere.Should()
            .ContainSingle()
            .Which.Should()
            .Contain("Christmas shop");
        unused!.Items.Select(x => x.Name).Should().Equal("unused_one");
    }

    [Fact]
    public async Task Delete_TakesTheFileAndItsRow()
    {
        await PutAsync("old_banner", Gif);

        (await Images.DeleteAsync("old_banner", PlayerId.Parse(1), Ct)).Should().BeTrue();

        Images.FilePathOf("old_banner").Should().BeNull();
        (await Images.ListAsync(null, null, 0, 50, Ct))!
            .Items.Select(x => x.Name)
            .Should()
            .NotContain("old_banner");
        (await Images.DeleteAsync("old_banner", PlayerId.Parse(1), Ct)).Should().BeFalse();
    }
}
