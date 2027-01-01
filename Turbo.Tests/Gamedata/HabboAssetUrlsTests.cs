using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Turbo.Gamedata.Configuration;
using Turbo.Habbo;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Gamedata.Enums;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>Where a hotel that follows another country's Habbo takes its files from.</summary>
public sealed class HabboAssetUrlsTests
{
    private const string DOMAIN = "com.br";
    private const string IMAGES = "https://images.habbo.com/";

    [Fact]
    public void every_country_takes_its_images_from_the_one_image_host() =>
        ImageAddresses(HabboUrls.DEFAULT).Should().OnlyContain(url => url.StartsWith(IMAGES));

    [Fact]
    public void the_shipped_settings_take_every_countrys_images_from_that_host_too()
    {
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
            .Build();
        var assets = settings.GetSection(AssetBundleConfig.SECTION_NAME).Get<AssetBundleConfig>()!;
        var gamedata = settings.GetSection(GamedataConfig.SECTION_NAME).Get<GamedataConfig>()!;

        ImageAddresses(assets.Urls() with { FurnitureFile = gamedata.FurnitureFileUrl })
            .Should()
            .OnlyContain(url => url.StartsWith(IMAGES));
    }

    private static string[] ImageAddresses(HabboUrls urls) =>
        [
            HabboAssetUrls.Furniture(
                urls,
                DOMAIN,
                new HabboLibrary(AssetBundleKind.Furniture, "chair", "1", null)
            ),
            HabboAssetUrls.FurnitureIcon(urls, DOMAIN, "1", "chair"),
            HabboAssetUrls.Gordon(urls, DOMAIN, "PRODUCTION-1", "effectmap.xml"),
            HabboAssetUrls.File(urls, AssetBundleKind.Badge, DOMAIN, "ADM.gif"),
            HabboAssetUrls.File(urls, AssetBundleKind.CatalogIcon, DOMAIN, "icon_1.png"),
            HabboAssetUrls.File(urls, AssetBundleKind.LibraryImage, DOMAIN, "a/b.png"),
            HabboAssetUrls.File(urls, AssetBundleKind.Sound, DOMAIN, "sound_machine_sample_0.mp3"),
        ];
}
