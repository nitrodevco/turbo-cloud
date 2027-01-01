using System.Net.Http;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Xunit;

namespace Turbo.Tests.Assets;

/// <summary>
/// A publish to a target with a public URL points the client's picture addresses at it, for each
/// kind of picture the hotel holds there, so players load the pictures from the hotel's host with
/// no address to set by hand. The client has nothing to fall back on, so a kind the target does not
/// hold keeps its address. The bundles' addresses are given to a hotel that has none, for the kinds
/// it has all of Habbo's of.
/// </summary>
public sealed class PublishedAddressesTests : IDisposable
{
    private const string PUBLIC_URL = "https://assets.example";

    private const string HABBO_LIBRARY = "//images.habbo.com/c_images/";

    private const string OWN_BADGES = "https://badges.example/%badgename%.gif";

    private const string OWN_EFFECTS = "https://own.example/%libname%.nitro";

    private readonly AssetPublishHotel _hotel = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _hotel.Dispose();

    [Theory]
    // Habbo's own is never the hotel's, in any country.
    [InlineData(HABBO_LIBRARY, null, null, null)]
    [InlineData("https://images.habbo.com.br/c_images/", null, null, null)]
    [InlineData("https://own.example/library", null, null, "https://own.example/library/")]
    // The library's variable still names Habbo's, but the hotel's other pictures are on its host.
    [InlineData(
        HABBO_LIBRARY,
        "https://pictures.example/images/catalog-icons/icon_%name%.png",
        null,
        "https://pictures.example/c_images/"
    )]
    // Laid out some other way, a host says nothing of where its library would be.
    [InlineData(HABBO_LIBRARY, "https://pictures.example/icons/%name%.png", null, null)]
    // What is published is where the pictures go, whatever the client uses today.
    [InlineData(
        "https://own.example/library/",
        null,
        PUBLIC_URL,
        "https://assets.example/c_images/"
    )]
    [InlineData(null, null, "http://localhost:8080", null)]
    [InlineData(null, null, "", null)]
    public void The_hotels_own_image_library_is_where_its_pictures_are_published_or_already_are(
        string? library,
        string? icons,
        string? target,
        string? expected
    )
    {
        var variables = new Dictionary<string, string>();

        if (library is not null)
            variables[ClientImageVariables.IMAGE_LIBRARY] = library;

        if (icons is not null)
            variables[ClientImageVariables.CATALOG_ICON] = icons;

        PublishedAddresses
            .LibraryOf(target is null ? [] : [target], variables)
            .Should()
            .Be(expected);
    }

    [Fact]
    public void Of_several_targets_the_image_library_is_the_one_the_client_uses()
    {
        PublishedAddresses
            .LibraryOf(
                ["https://test.example", PUBLIC_URL],
                new Dictionary<string, string>
                {
                    [ClientImageVariables.IMAGE_LIBRARY] = $"{PUBLIC_URL}/c_images/",
                }
            )
            .Should()
            .Be($"{PUBLIC_URL}/c_images/");
    }

    [Fact]
    public async Task A_publish_points_the_clients_pictures_at_its_target_for_the_kinds_it_holds()
    {
        await KeepAsync(ClientImageVariables.IMAGE_LIBRARY, HABBO_LIBRARY);
        await KeepAsync(ClientImageVariables.BADGE, OWN_BADGES);
        await _hotel.PutBundleAsync(
            "reception/hill.png",
            [1, 2, 3],
            Ct,
            kind: AssetBundleKind.LibraryImage
        );
        await _hotel.PutBundleAsync(
            "xmas_header.gif",
            [4, 5],
            Ct,
            kind: AssetBundleKind.CatalogImage
        );
        // Badges the hotel only uploaded: the host its address names has the rest.
        await _hotel.PutBundleAsync("ADM.gif", [6], Ct, kind: AssetBundleKind.Badge);
        await UploadedAsync(AssetBundleKind.Badge, "ADM.gif");

        var target = await AddTargetAsync(PUBLIC_URL + "/");
        var dry = await _hotel.PublishAsync(target.Id, Ct, dryRun: true);

        dry.Status.Should().Be(AssetJobStatus.Done);
        (await AddressesAsync())
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    [ClientImageVariables.IMAGE_LIBRARY] = HABBO_LIBRARY,
                    [ClientImageVariables.BADGE] = OWN_BADGES,
                }
            );

        var job = await _hotel.PublishAsync(target.Id, Ct);

        job.Status.Should().Be(AssetJobStatus.Done);
        job.Log.Should().Contain(x => x.StartsWith("The client loads its pictures from here now"));
        (await AddressesAsync())
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    [ClientImageVariables.IMAGE_LIBRARY] = $"{PUBLIC_URL}/c_images/",
                    [ClientImageVariables.CATALOG_IMAGE] =
                        $"{PUBLIC_URL}/images/catalog/%name%.gif",
                    [ClientImageVariables.BADGE] = OWN_BADGES,
                }
            );
        // What the client asks for under the address is where the publish put it.
        File.Exists(Path.Combine(_hotel.TargetFolder, "c_images", "reception", "hill.png"))
            .Should()
            .BeTrue();
        File.Exists(Path.Combine(_hotel.TargetFolder, "images", "catalog", "xmas_header.gif"))
            .Should()
            .BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("assets.example")]
    public async Task A_target_with_no_web_address_leaves_the_clients_pictures_where_they_were(
        string publicUrl
    )
    {
        await KeepAsync(ClientImageVariables.IMAGE_LIBRARY, HABBO_LIBRARY);
        await _hotel.PutBundleAsync(
            "reception/hill.png",
            [1, 2, 3],
            Ct,
            kind: AssetBundleKind.LibraryImage
        );

        var target = await AddTargetAsync(publicUrl);
        var job = await _hotel.PublishAsync(target.Id, Ct);

        job.Status.Should().Be(AssetJobStatus.Done);
        job.Log.Should().Contain(x => x.Contains("picture addresses are left as they are"));
        _hotel.Fakes.Log.Of(nameof(IGamedataVariableService.SetAsync)).Should().BeEmpty();
        (await AddressesAsync())[ClientImageVariables.IMAGE_LIBRARY].Should().Be(HABBO_LIBRARY);
    }

    [Fact]
    public async Task A_hotel_with_no_bundle_addresses_is_given_its_targets_for_the_kinds_it_has_all_of()
    {
        await KeepAsync(ClientBundleVariables.EFFECTS, OWN_EFFECTS);
        await _hotel.PutBundleAsync("chair", [1, 2, 3], Ct);
        _hotel.Whole.UnionWith([AssetBundleKind.Furniture, AssetBundleKind.Effect]);

        var target = await AddTargetAsync(PUBLIC_URL);
        var job = await _hotel.PublishAsync(target.Id, Ct);

        (await AddressesAsync())
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    [ClientBundleVariables.FURNITURE] =
                        $"{PUBLIC_URL}/bundled/furniture/%libname%.nitro",
                    [ClientBundleVariables.EFFECTS] = OWN_EFFECTS,
                }
            );
        File.Exists(_hotel.TargetFileOf("chair")).Should().BeTrue();
        // Players would see what the hotel lacks as placeholders, so those wait, and staff are told.
        job.Log.Should()
            .Contain(x =>
                x.Contains("Not pointed here yet")
                && x.Contains(ClientBundleVariables.AVATAR)
                && x.Contains(ClientBundleVariables.PETS)
            );

        _hotel.Whole.UnionWith([AssetBundleKind.Figure, AssetBundleKind.Pet]);
        await _hotel.PublishAsync(target.Id, Ct);

        (await AddressesAsync())
            .Should()
            .Contain(ClientBundleVariables.AVATAR, $"{PUBLIC_URL}/bundled/figures/%libname%.nitro")
            .And.Contain(ClientBundleVariables.PETS, $"{PUBLIC_URL}/bundled/pet/%libname%.nitro");
    }

    [Fact]
    public async Task A_hotel_that_has_every_bundle_address_keeps_them_and_Habbo_is_not_asked()
    {
        foreach (
            var key in new[]
            {
                ClientBundleVariables.AVATAR,
                ClientBundleVariables.EFFECTS,
                ClientBundleVariables.FURNITURE,
                ClientBundleVariables.PETS,
            }
        )
            await KeepAsync(key, OWN_EFFECTS);

        _hotel.Whole.Add(AssetBundleKind.Furniture);
        await _hotel.PutBundleAsync("chair", [1, 2, 3], Ct);

        var target = await AddTargetAsync(PUBLIC_URL);
        await _hotel.PublishAsync(target.Id, Ct);

        (await AddressesAsync()).Values.Should().OnlyContain(x => x == OWN_EFFECTS);
        _hotel.Fakes.Log.Of(nameof(IAssetSyncService.PreviewAsync)).Should().BeEmpty();
    }

    [Fact]
    public async Task While_Habbo_does_not_answer_the_pictures_are_pointed_and_the_bundles_wait()
    {
        _hotel.Fakes.Handlers[nameof(IAssetSyncService.PreviewAsync)] = _ =>
            Task.FromException<AssetSyncPreview>(new HttpRequestException("Habbo is away."));
        await _hotel.PutBundleAsync("xmas.gif", [4], Ct, kind: AssetBundleKind.CatalogImage);

        var target = await AddTargetAsync(PUBLIC_URL);
        var job = await _hotel.PublishAsync(target.Id, Ct);

        job.Status.Should().Be(AssetJobStatus.Done);
        job.Log.Should().Contain(x => x.Contains("Habbo is away."));
        (await AddressesAsync()).Keys.Should().Equal(ClientImageVariables.CATALOG_IMAGE);
    }

    private Task<AssetPublishTargetSnapshot> AddTargetAsync(string publicUrl) =>
        _hotel.Publishing.CreateTargetAsync(
            new PublishTargetEdit
            {
                Name = "Asset host",
                Protocol = PublishProtocol.Folder,
                RemotePath = _hotel.TargetFolder,
                PublicUrl = publicUrl,
            },
            Ct
        );

    private async Task KeepAsync(string key, string address)
    {
        await using var dbCtx = await _hotel.Db.CreateDbContextAsync(Ct);

        dbCtx.GamedataVariables.Add(
            new GamedataVariableEntity { Key = key, Value = JsonSerializer.Serialize(address) }
        );
        await dbCtx.SaveChangesAsync(Ct);
    }

    private async Task UploadedAsync(AssetBundleKind kind, string name)
    {
        await using var dbCtx = await _hotel.Db.CreateDbContextAsync(Ct);

        await dbCtx
            .AssetBundles.Where(x => x.Kind == kind && x.Name == name)
            .ExecuteUpdateAsync(x => x.SetProperty(b => b.Source, AssetBundleSource.Upload), Ct);
    }

    /// <summary>The hotel's picture addresses, as the text the client reads.</summary>
    private async Task<Dictionary<string, string>> AddressesAsync()
    {
        await using var dbCtx = await _hotel.Db.CreateDbContextAsync(Ct);

        string[] keys =
        [
            ClientImageVariables.IMAGE_LIBRARY,
            ClientImageVariables.CATALOG_IMAGE,
            ClientImageVariables.CATALOG_ICON,
            ClientImageVariables.FURNI_ICON,
            ClientImageVariables.BADGE,
            ClientBundleVariables.AVATAR,
            ClientBundleVariables.EFFECTS,
            ClientBundleVariables.FURNITURE,
            ClientBundleVariables.PETS,
        ];

        return (
            await dbCtx.GamedataVariables.Where(x => keys.Contains(x.Key)).ToListAsync(Ct)
        ).ToDictionary(x => x.Key, x => JsonSerializer.Deserialize<string>(x.Value)!);
    }
}
