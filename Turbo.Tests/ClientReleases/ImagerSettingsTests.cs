using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.ClientReleases;
using Turbo.Gamedata.ClientReleases.Imager;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Runtime.Jobs;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Turbo.WebApi.Configuration;
using Xunit;

namespace Turbo.Tests.ClientReleases;

/// <summary>
/// What the hotel has its imager draw from: the folder its artwork is published to when that is on
/// this server, the public address when it is not, and its own gamedata files. They read what the
/// hotel asks for, so no service runs; <see cref="ClientImagerTests"/> has one that answers.
/// </summary>
public sealed class ImagerSettingsTests : IDisposable
{
    private const string ASSETS = "https://assets.test";
    private const string WEB_HOST = "http://127.0.0.1:8090";

    private static readonly string[] BUNDLES =
    [
        "bundled/templates/habbo-avatar-render-lib.nitro",
        "bundled/figures/hh_human_body.nitro",
        "bundled/effects/Dance1.nitro",
        "bundled/pet/dog.nitro",
        "bundled/furniture/chair.nitro",
        "c_images/Badgeparts/badgepart_base_basic_1.png",
    ];

    private readonly string _temp = Directory.CreateTempSubdirectory("turbo-imager-").FullName;
    private readonly SqliteDb _db = new();
    private readonly TestOptionsMonitor<ClientUpdateConfig> _config = new(
        new ClientUpdateConfig { RunImager = true }
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Web => Path.Combine(_temp, "web");

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    [Theory]
    [InlineData("https://assets.test")]
    [InlineData("http://assets.test/")]
    [InlineData("//assets.test")]
    public async Task Artwork_published_to_a_folder_here_is_read_from_that_folder(string publicUrl)
    {
        Publish(AddTarget(PublishProtocol.Folder, publicUrl), BUNDLES);
        PointClientAt(ASSETS);

        var settings = await ReadAsync();

        settings["IMAGER_TEMPLATES_URL"].Should().Be(OnDisk("bundled/templates/%libname%.nitro"));
        settings["IMAGER_FIGURE_BUNDLE_URL"].Should().Be(OnDisk("bundled/figures/%libname%.nitro"));
        settings["IMAGER_EFFECT_BUNDLE_URL"].Should().Be(OnDisk("bundled/effects/%libname%.nitro"));
        settings["IMAGER_PET_BUNDLE_URL"].Should().Be(OnDisk("bundled/pet/%libname%.nitro"));
        settings["IMAGER_FURNITURE_BUNDLE_URL"]
            .Should()
            .Be(OnDisk("bundled/furniture/%libname%.nitro"));
        settings["IMAGER_BADGE_PART_URL"].Should().Be(OnDisk("c_images/Badgeparts/"));
    }

    [Fact]
    public async Task Artwork_published_to_another_server_is_read_by_its_public_address()
    {
        Publish(AddTarget(PublishProtocol.Sftp, ASSETS), BUNDLES);

        // Whether the client is told of it or, as before a first whole publish, not yet.
        var untold = await ReadAsync();
        PointClientAt(ASSETS);
        var told = await ReadAsync();

        told.Should().BeEquivalentTo(untold);
        told["IMAGER_TEMPLATES_URL"]
            .Should()
            .Be("https://assets.test/bundled/templates/%libname%.nitro");
        told["IMAGER_FURNITURE_BUNDLE_URL"]
            .Should()
            .Be("https://assets.test/bundled/furniture/%libname%.nitro");
        told["IMAGER_BADGE_PART_URL"].Should().Be("https://assets.test/c_images/Badgeparts/");
    }

    /// <summary>A publish never tells the client where the templates are, and the rest only once it is whole.</summary>
    [Fact]
    public async Task What_the_client_is_not_told_of_is_read_where_it_was_published()
    {
        Publish(AddTarget(PublishProtocol.Folder, ASSETS), BUNDLES);

        var settings = await ReadAsync();

        settings["IMAGER_TEMPLATES_URL"].Should().Be(OnDisk("bundled/templates/%libname%.nitro"));
        settings["IMAGER_BADGE_PART_URL"].Should().Be(OnDisk("c_images/Badgeparts/"));
    }

    [Fact]
    public async Task What_was_published_nowhere_is_left_out()
    {
        // Templates, but not the one that holds the avatar data.
        Publish(
            AddTarget(PublishProtocol.Folder, ASSETS),
            "bundled/templates/habbo-window-lib.nitro",
            "c_images/Quests/quest.png"
        );

        (await ReadAsync())
            .Keys.Should()
            .BeEquivalentTo(
                "IMAGER_FIGUREMAP_URL",
                "IMAGER_FIGUREDATA_URL",
                "IMAGER_EFFECTMAP_URL",
                "IMAGER_FURNIDATA_URL",
                "IMAGER_BADGE_PARTS",
                "IMAGER_BADGE_PART_URL"
            );
    }

    /// <summary>The imager does not start without an address for them, and then draws no avatar either.</summary>
    [Fact]
    public async Task Badge_parts_not_published_yet_do_not_keep_avatars_from_being_drawn()
    {
        Publish(
            AddTarget(PublishProtocol.Folder, ASSETS),
            [.. BUNDLES.Where(x => x.StartsWith("bundled/", StringComparison.Ordinal))]
        );

        var settings = await ReadAsync();

        settings["IMAGER_FIGURE_BUNDLE_URL"].Should().Be(OnDisk("bundled/figures/%libname%.nitro"));
        settings["IMAGER_BADGE_PART_URL"].Should().Be("https://assets.test/c_images/Badgeparts/");
    }

    [Fact]
    public async Task A_folder_without_a_kind_leaves_that_kind_to_its_address()
    {
        // An imager that is given a folder that is not there does not start.
        Publish(AddTarget(PublishProtocol.Folder, ASSETS), "bundled/figures/hh_human_body.nitro");
        PointClientAt(ASSETS);

        var settings = await ReadAsync();

        settings["IMAGER_FIGURE_BUNDLE_URL"].Should().Be(OnDisk("bundled/figures/%libname%.nitro"));
        settings["IMAGER_PET_BUNDLE_URL"]
            .Should()
            .Be("https://assets.test/bundled/pet/%libname%.nitro");
    }

    [Fact]
    public async Task What_players_load_from_elsewhere_the_imager_does_too()
    {
        // The hotel has a target, which its client does not load from.
        Publish(AddTarget(PublishProtocol.Folder, ASSETS), BUNDLES);
        PointClientAt("https://cdn.test/habbo");
        SetVariable("figuremap.url", "https://cdn.test/habbo/FigureMap.json");

        var settings = await ReadAsync();

        settings["IMAGER_FIGURE_BUNDLE_URL"]
            .Should()
            .Be("https://cdn.test/habbo/bundled/figures/%libname%.nitro");
        settings["IMAGER_FIGUREMAP_URL"].Should().Be("https://cdn.test/habbo/FigureMap.json");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://hotel.test/files/figuredata_json/0123456789")]
    [InlineData("/gamedata/figuredata_json/0")]
    public async Task The_hotels_own_files_are_asked_of_its_web_host_here(string? figureData)
    {
        if (figureData is not null)
            SetVariable("figuredata.url", figureData);

        SetVariable(
            "furnituredata.url",
            "/gamedata/furnidata_json/0",
            GamedataFiles.FURNITURE_DATA
        );

        var settings = await ReadAsync(
            new GamedataConfig { Enabled = true, PublicUrl = "https://hotel.test/files" }
        );

        settings["IMAGER_FIGUREDATA_URL"].Should().Be($"{WEB_HOST}/gamedata/figuredata_json/0");
        settings["IMAGER_FIGUREMAP_URL"].Should().Be($"{WEB_HOST}/gamedata/figuremap_json/0");
        settings["IMAGER_EFFECTMAP_URL"].Should().Be($"{WEB_HOST}/gamedata/effectmap_json/0");
        settings["IMAGER_FURNIDATA_URL"].Should().Be($"{WEB_HOST}/gamedata/furnidata_json/0");
        settings["IMAGER_BADGE_PARTS"].Should().Be($"{WEB_HOST}/gamedata/badgeparts_json/0");
    }

    [Fact]
    public async Task A_hotel_that_serves_no_gamedata_gives_none_of_its_files()
    {
        SetVariable("furnituredata.url", "https://cdn.test/furnidata.json");

        (await ReadAsync(new GamedataConfig { Enabled = false }))
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["IMAGER_FURNIDATA_URL"] = "https://cdn.test/furnidata.json",
                }
            );
    }

    /// <summary>A pet's type is its place in the list, so a place without one stays.</summary>
    [Fact]
    public async Task Pet_types_keep_their_places()
    {
        SetVariable("renderer.petTypes", new[] { "dog", "", "croco" });

        (await ReadAsync())["IMAGER_PET_TYPES"].Should().Be("dog,,croco");
    }

    [Fact]
    public async Task The_service_is_handed_the_build_with_its_settings()
    {
        var target = AddTarget(PublishProtocol.Folder, ASSETS);
        Publish(target, BUNDLES);
        using var imager = NewImager();
        await using var service = new ImagerServiceStub(Releases);

        var build = imager.Keep("abc", NewPackage())!;
        await imager.HandOverAsync(build, new Silent(), Ct);

        Path.Combine(service.Folder, build.Build, "dist", "main.js")
            .Should()
            .Match(x => File.Exists(x));
        Directory
            .EnumerateFileSystemEntries(Path.Combine(service.Folder, build.Build))
            .Select(x => Path.GetFileName(x))
            .Should()
            .BeEquivalentTo("dist", "data", "package.json");
        SettingsIn(service).Should().BeEquivalentTo(await ReadAsync());
    }

    [Fact]
    public async Task It_starts_anew_when_what_it_draws_from_moved_and_only_then()
    {
        using var imager = NewImager();
        await using var service = new ImagerServiceStub(Releases);
        await imager.HandOverAsync(imager.Keep("abc", NewPackage())!, new Silent(), Ct);
        var first = service.Wanted!.Value;

        await imager.RefreshAsync(Ct);
        RequestIn(service).Should().Be(first.GetProperty("request").GetString());

        // The hotel's first publish.
        Publish(AddTarget(PublishProtocol.Folder, ASSETS), BUNDLES);
        await imager.RefreshAsync(Ct);

        RequestIn(service).Should().NotBe(first.GetProperty("request").GetString());
        service
            .Wanted!.Value.GetProperty("build")
            .GetString()
            .Should()
            .Be(first.GetProperty("build").GetString());
        SettingsIn(service)["IMAGER_FIGURE_BUNDLE_URL"]
            .Should()
            .Be(OnDisk("bundled/figures/%libname%.nitro"));
    }

    [Fact]
    public async Task One_that_is_off_is_left_alone()
    {
        using var imager = NewImager();
        await using var service = new ImagerServiceStub(Releases);
        await imager.HandOverAsync(imager.Keep("abc", NewPackage())!, new Silent(), Ct);
        _config.Set(new ClientUpdateConfig { RunImager = false });
        await imager.FollowAsync("abc", Ct);
        var request = RequestIn(service);

        Publish(AddTarget(PublishProtocol.Folder, ASSETS), BUNDLES);
        await imager.RefreshAsync(Ct);

        RequestIn(service).Should().Be(request);

        // It is told as it is turned on.
        _config.Set(new ClientUpdateConfig { RunImager = true });
        await imager.FollowAsync("abc", Ct);

        SettingsIn(service).Should().ContainKey("IMAGER_FIGURE_BUNDLE_URL");
    }

    /// <summary>An older server named only its own address, and the service waits for the settings.</summary>
    [Fact]
    public async Task What_an_older_server_asked_for_is_given_its_settings()
    {
        using var imager = NewImager();
        await using var service = new ImagerServiceStub(Releases);
        Directory.CreateDirectory(service.Folder);
        await File.WriteAllTextAsync(
            Path.Combine(service.Folder, "wanted.json"),
            """{"request":"before","build":"abc-1","commit":"abc","hotel":"http://127.0.0.1:8090","run":true}""",
            Ct
        );

        await imager.RefreshAsync(Ct);

        RequestIn(service).Should().NotBe("before");
        service.Wanted!.Value.GetProperty("build").GetString().Should().Be("abc-1");
        SettingsIn(service).Should().BeEquivalentTo(await ReadAsync());
    }

    private string Releases => Path.Combine(_temp, "releases");

    private static string? RequestIn(ImagerServiceStub service) =>
        service.Wanted!.Value.GetProperty("request").GetString();

    private static Dictionary<string, string> SettingsIn(ImagerServiceStub service) =>
        service.Wanted!.Value.GetProperty("settings").Deserialize<Dictionary<string, string>>()!;

    private string OnDisk(string path) =>
        Path.Combine(Web, path.Replace('/', Path.DirectorySeparatorChar));

    private async Task<IReadOnlyDictionary<string, string>> ReadAsync(
        GamedataConfig? gamedata = null
    ) => await NewSettings(gamedata).ReadAsync(Ct);

    /// <summary>A hotel whose web host listens on every address, and serves its gamedata unless a test says otherwise.</summary>
    private ImagerSettings NewSettings(GamedataConfig? gamedata = null) =>
        new(
            _db,
            Options.Create(gamedata ?? new GamedataConfig { Enabled = true }),
            Options.Create(new WebApiConfig { Url = ClientReleaseHotel.WEB_HOST })
        );

    private ClientImager NewImager() =>
        new(
            new ClientReleaseStore(
                Options.Create(new ClientUpdateConfig { Directory = Releases }),
                new AssetPublishHotel.TestEnvironment(_temp),
                NullLogger<ClientReleaseStore>.Instance
            ),
            _config,
            NewSettings(),
            TimeProvider.System,
            NullLogger<ClientImager>.Instance
        );

    /// <summary>What a build leaves in the imager's package.</summary>
    private string NewPackage()
    {
        var package = Path.Combine(_temp, "package");

        foreach (
            var file in new[]
            {
                "dist/main.js",
                "dist/node_modules/canvas.js",
                "data/badge-parts.json",
                "package.json",
            }
        )
        {
            var path = Path.Combine(package, file);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{}");
        }

        return package;
    }

    private AssetPublishTargetEntity AddTarget(PublishProtocol protocol, string publicUrl)
    {
        var target = new AssetPublishTargetEntity
        {
            Name = "Asset host",
            Protocol = protocol,
            RemotePath = protocol == PublishProtocol.Folder ? Web : "/var/www/assets",
            PublicUrl = publicUrl,
        };

        Save(target);

        return target;
    }

    /// <summary>The files at the target, as a publish records them, and in its folder when it is one.</summary>
    private void Publish(AssetPublishTargetEntity target, params string[] files)
    {
        foreach (var file in files)
        {
            Save(
                new AssetPublishedFileEntity
                {
                    TargetEntityId = target.Id,
                    Path = file,
                    Hash = "0",
                }
            );

            if (target.Protocol != PublishProtocol.Folder)
                continue;

            Directory.CreateDirectory(Path.GetDirectoryName(OnDisk(file))!);
            File.WriteAllText(OnDisk(file), "");
        }
    }

    private void PointClientAt(string host)
    {
        SetVariable("asset.bundles.templates", $"{host}/bundled/templates/%libname%.nitro");
        SetVariable("asset.bundles.avatar", $"{host}/bundled/figures/%libname%.nitro");
        SetVariable("asset.bundles.effects", $"{host}/bundled/effects/%libname%.nitro");
        SetVariable("asset.bundles.pets", $"{host}/bundled/pet/%libname%.nitro");
        SetVariable("asset.bundles.furni", $"{host}/bundled/furniture/%libname%.nitro");
        SetVariable("image.library.badgepart.url", $"{host}/c_images/Badgeparts/");
    }

    private void SetVariable(string key, object value, string? file = null) =>
        Save(
            new GamedataVariableEntity
            {
                Key = key,
                Value = JsonSerializer.Serialize(value),
                LinkedFile = file,
            }
        );

    private void Save(object entity)
    {
        using var dbCtx = _db.CreateDbContext();

        dbCtx.Add(entity);
        dbCtx.SaveChanges();
    }

    private sealed class Silent : IHostJobProgress
    {
        public void Step(string phase, int total) { }

        public void Phase(string phase) { }

        public void Advance(bool failed = false) { }

        public void Log(string line) { }
    }
}
