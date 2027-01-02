using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Entities.Pets;
using Turbo.Gamedata.Assets;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Tests.Catalog;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Assets;

/// <summary>
/// The bundles' checks go over every bundle, definition and file, so what they found is kept, and
/// they go over them again as soon as anything they look at changes, a file taken out of the
/// folder by hand included.
/// </summary>
public sealed class AssetBundleChecksTests : IDisposable
{
    private readonly SentCommands _sent = new();
    private readonly CatalogFixture _catalog;
    private readonly AssetFolder _folder;
    private readonly AssetBundleService _service;
    private int _lastBundleId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AssetBundleChecksTests()
    {
        _catalog = new CatalogFixture(_sent);
        _folder = new AssetFolder(_catalog.Db);
        _service = new AssetBundleService(
            _catalog.Db,
            Options.Create(_folder.Config),
            _folder.Store,
            new AssetBundleChecks(_catalog.Db, Options.Create(_folder.Config), _folder.Store),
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
        _catalog.Dispose();
    }

    [Fact]
    public async Task What_they_found_is_kept_for_every_page_that_asks()
    {
        await BundleAsync(AssetBundleKind.Furniture, "chair");
        await BundleAsync(AssetBundleKind.Furniture, "poster");

        var found = await FoundAsync();

        found.Should().Equal(("furniture-missing", 1));
        _sent.Clear();

        (await FoundAsync()).Should().Equal(found);
        (await _service.GetOverviewAsync(Ct)).Errors.Should().Be(1);
        (await _service.GetCheckFindingsAsync(Ct))
            .Should()
            .ContainSingle()
            .Which.Label.Should()
            .Be("pet5");

        // Neither the bundles nor the definitions are read by name again.
        _sent
            .Reading("asset_bundles")
            .Concat(_sent.Reading("furniture_definitions"))
            .Should()
            .NotBeEmpty()
            .And.NotContain(x => x.Contains("\"name\""));
    }

    [Fact]
    public async Task They_look_again_when_anything_they_look_at_changes()
    {
        await BundleAsync(AssetBundleKind.Furniture, "chair");
        await BundleAsync(AssetBundleKind.Furniture, "poster");
        await BundleAsync(AssetBundleKind.Furniture, "pet5");
        await BundleAsync(AssetBundleKind.LibraryImage, "album/one.png");
        await BundleAsync(AssetBundleKind.LibraryImage, "album/two.png");
        (await FoundAsync()).Should().BeEmpty();

        // A definition added.
        _catalog.AddDefinition(20, "lamp");
        (await FoundAsync()).Should().Equal(("furniture-missing", 1));

        // Its bundle kept.
        await BundleAsync(AssetBundleKind.Furniture, "lamp");
        (await FoundAsync()).Should().BeEmpty();

        // A file taken out by hand, from a kind's folder and from one under it.
        await TakeOutAsync(AssetBundleKind.Furniture, "lamp");
        (await FoundAsync()).Should().Equal(("file-missing", 1));
        await TakeOutAsync(AssetBundleKind.LibraryImage, "album/one.png");
        (await FoundAsync()).Should().Equal(("file-missing", 2));

        // An effect put on sale, and a pet type given a breed.
        _catalog.Db.Insert(
            new CatalogProductEntity
            {
                Id = 900,
                CatalogOfferEntityId = CatalogFixture.SOLD,
                ProductType = ProductType.Effect,
                ExtraParam = "7",
                Quantity = 1,
                Offer = null!,
            }
        );
        (await FoundAsync()).Should().Equal(("file-missing", 2), ("effects-missing", 1));
        _catalog.Db.Insert(
            new PetBreedEntity
            {
                Id = 1,
                TypeId = 3,
                PaletteId = 1,
                BreedId = 0,
            }
        );
        (await FoundAsync())
            .Should()
            .Equal(("file-missing", 2), ("effects-missing", 1), ("pets-missing", 1));

        // A library that is the type since.
        await BundleAsync(AssetBundleKind.Pet, "bear");
        _catalog.Db.Insert(
            new PetTypeEntity
            {
                Id = 3,
                Library = "bear",
                HabboId = 3,
            }
        );
        (await FoundAsync()).Should().Equal(("file-missing", 2), ("effects-missing", 1));

        // A bundle that failed on the next sync.
        await using (var ctx = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            var chair = await ctx.AssetBundles.SingleAsync(x => x.Name == "chair", Ct);

            chair.Error = "Habbo has no file at its address.";
            // Later than every other bundle's, however long the steps before took.
            chair.UpdatedAt = DateTime.UtcNow.AddSeconds(1);
            await ctx.SaveChangesAsync(Ct);
        }

        (await FoundAsync())
            .Should()
            .Equal(("file-missing", 2), ("failed", 1), ("effects-missing", 1));
    }

    private async Task<(string Id, int Count)[]> FoundAsync() =>
        [
            .. (await _service.GetChecksAsync(Ct))
                .Where(x => x.Count > 0)
                .Select(x => (x.Id, x.Count)),
        ];

    /// <summary>
    /// Deletes a bundle's file, later than the files before it came: the folder's time says that it
    /// changed, and Windows' file times stand still for up to 16 ms at a time.
    /// </summary>
    private async Task TakeOutAsync(AssetBundleKind kind, string name)
    {
        await Task.Delay(50, Ct);
        File.Delete(_folder.Store.FullPathOf(kind, name));
    }

    private async Task BundleAsync(AssetBundleKind kind, string name) =>
        _catalog.Db.Insert(
            new AssetBundleEntity
            {
                Id = ++_lastBundleId,
                Kind = kind,
                Name = name,
                Source = AssetBundleSource.Habbo,
                Hash = await _folder.Store.WriteAsync(kind, name, [1], Ct),
                Size = 1,
                UpdatedAt = DateTime.UtcNow,
            }
        );
}
