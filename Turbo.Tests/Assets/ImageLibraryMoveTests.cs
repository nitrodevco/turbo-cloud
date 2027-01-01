using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Entities.Assets;
using Turbo.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Assets;

/// <summary>
/// The catalog's pictures and icons and the badges of a hotel synced before they were kept in the
/// image library's <c>c_images/catalogue</c> and <c>c_images/album1584</c>, brought there as the
/// server starts: nothing a player sees or staff uploaded is lost, and each file has one record.
/// </summary>
public sealed class ImageLibraryMoveTests : IDisposable
{
    private const string PICTURES = "images/catalog";
    private const string ICONS = "images/catalog-icons";
    private const string BADGES = "images/badges";
    private const string CATALOGUE = "c_images/catalogue";
    private const string ALBUM = "c_images/album1584";

    private readonly SqliteDb _db = new();
    private readonly AssetFolder _folder;
    private readonly CapturingLogger<ImageLibraryMove> _logger = new();

    public ImageLibraryMoveTests() => _folder = new AssetFolder(_db);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _folder.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task The_pictures_icons_and_badges_move_with_their_records_and_the_old_folders_go()
    {
        Put(PICTURES, "header.gif", "header");
        Put(ICONS, "icon_1.png", "icon");
        Put(BADGES, "ADM.gif", "staff");
        // One staff put in the folder by hand, which has no record.
        Put(PICTURES, "by_hand.png", "hand");
        await RecordAsync(AssetBundleKind.CatalogImage, "header.gif", "header");
        await RecordAsync(AssetBundleKind.CatalogIcon, "icon_1.png", "icon");
        await RecordAsync(AssetBundleKind.Badge, "ADM.gif", "staff");

        await StartAsync();

        Read("header.gif").Should().Be("header");
        Read("icon_1.png").Should().Be("icon");
        Read("by_hand.png").Should().Be("hand");
        Read("ADM.gif", ALBUM).Should().Be("staff");
        Directory.Exists(Path.Combine(_folder.Store.Root, BADGES)).Should().BeFalse();
        Directory.Exists(Path.Combine(_folder.Store.Root, PICTURES)).Should().BeFalse();
        Directory.Exists(Path.Combine(_folder.Store.Root, ICONS)).Should().BeFalse();
        (await RowsAsync())
            .Should()
            .BeEquivalentTo([
                (AssetBundleKind.CatalogImage, "header.gif"),
                (AssetBundleKind.CatalogIcon, "icon_1.png"),
                (AssetBundleKind.Badge, "ADM.gif"),
            ]);
        _logger.AtLeast(LogLevel.Warning).Should().BeEmpty();
    }

    [Fact]
    public async Task A_picture_the_library_kept_there_becomes_its_kinds_and_the_rest_stays_the_librarys()
    {
        Put(CATALOGUE, "feature_xmas.png", "feature");
        Put(CATALOGUE, "icon_360.png", "chest");
        Put(ALBUM, "X1517.gif", "badge");
        Put(ALBUM, "NO2.png", "notice");
        Put("c_images/web_promo", "summer.png", "summer");
        await RecordAsync(AssetBundleKind.LibraryImage, "catalogue/feature_xmas.png", "feature");
        await RecordAsync(AssetBundleKind.LibraryImage, "catalogue/icon_360.png", "chest");
        await RecordAsync(AssetBundleKind.LibraryImage, "album1584/X1517.gif", "badge");
        await RecordAsync(AssetBundleKind.LibraryImage, "album1584/NO2.png", "notice");
        await RecordAsync(AssetBundleKind.LibraryImage, "web_promo/summer.png", "summer");

        await StartAsync();

        (await RowsAsync())
            .Should()
            .BeEquivalentTo([
                (AssetBundleKind.CatalogImage, "feature_xmas.png"),
                (AssetBundleKind.CatalogIcon, "icon_360.png"),
                (AssetBundleKind.Badge, "X1517.gif"),
                (AssetBundleKind.LibraryImage, "album1584/NO2.png"),
                (AssetBundleKind.LibraryImage, "web_promo/summer.png"),
            ]);
        Read("feature_xmas.png").Should().Be("feature");
    }

    [Theory]
    // Both are Habbo's: the one the catalog showed.
    [InlineData(AssetBundleSource.Habbo, AssetBundleSource.Habbo, "catalog", false)]
    [InlineData(AssetBundleSource.Upload, AssetBundleSource.Habbo, "catalog", false)]
    [InlineData(AssetBundleSource.Habbo, AssetBundleSource.Upload, "library", false)]
    // Two uploads: neither is thrown away.
    [InlineData(AssetBundleSource.Upload, AssetBundleSource.Upload, "library", true)]
    public async Task Of_two_pictures_of_one_name_an_upload_is_kept(
        AssetBundleSource catalog,
        AssetBundleSource library,
        string kept,
        bool otherStays
    )
    {
        Put(PICTURES, "promo.gif", "catalog");
        Put(CATALOGUE, "promo.gif", "library");
        await RecordAsync(AssetBundleKind.CatalogImage, "promo.gif", "catalog", catalog);
        await RecordAsync(AssetBundleKind.LibraryImage, "catalogue/promo.gif", "library", library);

        // Started twice: what the first decided, the second keeps.
        await StartAsync();
        await StartAsync();

        Read("promo.gif").Should().Be(kept);
        File.Exists(Path.Combine(_folder.Store.Root, PICTURES, "promo.gif"))
            .Should()
            .Be(otherStays);

        await using var dbCtx = await _db.CreateDbContextAsync(Ct);
        var row = await dbCtx.AssetBundles.SingleAsync(Ct);

        (row.Kind, row.Name, row.Hash)
            .Should()
            .Be((AssetBundleKind.CatalogImage, "promo.gif", HashOf(kept)));
    }

    private Task StartAsync() => new ImageLibraryMove(_db, _folder.Store, _logger).StartAsync(Ct);

    private void Put(string folder, string file, string content)
    {
        var path = Path.Combine(_folder.Store.Root, folder, file);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private string Read(string file, string folder = CATALOGUE) =>
        File.ReadAllText(Path.Combine(_folder.Store.Root, folder, file));

    private static string HashOf(string content) =>
        GamedataBytes.Hash(Encoding.UTF8.GetBytes(content));

    private async Task RecordAsync(
        AssetBundleKind kind,
        string name,
        string content,
        AssetBundleSource source = AssetBundleSource.Habbo
    )
    {
        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        dbCtx.AssetBundles.Add(
            new AssetBundleEntity
            {
                Kind = kind,
                Name = name,
                Source = source,
                Hash = HashOf(content),
                Size = content.Length,
            }
        );
        await dbCtx.SaveChangesAsync(Ct);
    }

    private async Task<List<(AssetBundleKind Kind, string Name)>> RowsAsync()
    {
        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        return
        [
            .. (await dbCtx.AssetBundles.AsNoTracking().ToListAsync(Ct)).Select(x =>
                (x.Kind, x.Name)
            ),
        ];
    }
}
