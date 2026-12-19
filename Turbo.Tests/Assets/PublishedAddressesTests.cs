using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Gamedata;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Xunit;

namespace Turbo.Tests.Assets;

/// <summary>
/// A publish to a target with a public URL points the client's picture addresses at it, for each
/// kind of picture the hotel holds there, so players load the pictures from the hotel's host with
/// no address to set by hand. The client has nothing to fall back on, so a kind the target does not
/// hold keeps its address.
/// </summary>
public sealed class PublishedAddressesTests : IDisposable
{
    private const string PUBLIC_URL = "https://assets.example";

    private const string HABBO_LIBRARY = "//images.habbo.com/c_images/";

    private const string OWN_BADGES = "https://badges.example/%badgename%.gif";

    private readonly AssetPublishHotel _hotel = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _hotel.Dispose();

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

    private Task<AssetPublishTargetSnapshot> AddTargetAsync(string publicUrl) =>
        _hotel.Publishing.CreateTargetAsync(
            new AssetPublishTargetEdit
            {
                Name = "Asset host",
                Protocol = AssetPublishProtocol.Folder,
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
        ];

        return (
            await dbCtx.GamedataVariables.Where(x => keys.Contains(x.Key)).ToListAsync(Ct)
        ).ToDictionary(x => x.Key, x => JsonSerializer.Deserialize<string>(x.Value)!);
    }
}
