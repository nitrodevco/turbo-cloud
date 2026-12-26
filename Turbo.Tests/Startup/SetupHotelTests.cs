using System.Net.Http;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Admin.Configuration;
using Turbo.Database.Entities.Assets;
using Turbo.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Habbo;
using Turbo.Gamedata.Variables;
using Turbo.Habbo;
using Turbo.Main.Startup;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Turbo.Web.Configuration;
using Xunit;

namespace Turbo.Tests.Startup;

/// <summary>
/// <c>Turbo.Main setup --hotel</c>, with the settings file the setup script wrote: its addresses are
/// the hotel's, whatever the panel said before, the client is told the ones it asks for, and the
/// asset host is one of the panel's publish targets.
/// </summary>
public sealed class SetupHotelTests : IDisposable
{
    private const string SITE = "Turbo:Web:SiteUrl";

    private const string FILE = """
        {
            "Turbo": {
                "Web": { "Enabled": true, "SiteUrl": "https://example.com" },
                "Admin": {
                    "Enabled": true,
                    "PanelUrl": "https://admin.example.com",
                    "ImagerUrl": "https://imager.example.com/"
                },
                "ClientUpdate": { "BuildToken": "of-the-file" }
            }
        }
        """;

    private readonly SqliteDb _db = new();
    private readonly AssetPublishHotel _assets = new();
    private readonly SettingsHarness _settings;
    private readonly ServiceProvider _services;
    private readonly string _folder = Directory.CreateTempSubdirectory("turbo-setup-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public SetupHotelTests()
    {
        _settings = new SettingsHarness(_db, FILE, Register);

        var services = new ServiceCollection();

        services.AddSingleton<IServerSettings>(_settings.Settings);
        services.AddSingleton<IOptionsMonitor<AdminConfig>>(
            new LiveOptions<AdminConfig>(_settings.Live<AdminConfig>)
        );
        services.AddSingleton<IAssetPublishService>(_assets.Publishing);
        services.AddSingleton<IGamedataVariableService>(
            new GamedataVariableService(
                _db,
                Options.Create(new GamedataConfig()),
                Fakes.Create<IGamedataFileService>(),
                new GamedataWriteLock(),
                _settings.Settings,
                new HabboGamedataClient(
                    Fakes.Create<IHttpClientFactory>(),
                    NullLogger<HabboGamedataClient>.Instance
                ),
                NullLogger<GamedataVariableService>.Instance
            )
        );
        _services = services.BuildServiceProvider();
    }

    private Fakes Fakes { get; } = new();

    public void Dispose()
    {
        _services.Dispose();
        _settings.Dispose();
        _assets.Dispose();
        _db.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task TheFilesAddresses_AreTheHotels_AgainAfterThePanelSetOthers()
    {
        await _settings.Settings.SaveAsync(
            SITE,
            "\"https://old.example.com\"",
            new PlayerId(7),
            Ct
        );
        _settings.Live<WebConfig>().SiteUrl.Should().Be("https://old.example.com");

        var said = await ApplyAsync("{}");

        _settings.Live<WebConfig>().SiteUrl.Should().Be("https://example.com");
        said.Should().Contain(SITE);
        (await ApplyAsync("{}")).Should().NotContain(SITE, "there is nothing over it any more");
    }

    [Fact]
    public async Task TheClientsBuildToken_IsTheFiles_WhichItsBuildHasToo()
    {
        await _settings.Settings.SaveAsync(
            "Turbo:ClientUpdate:BuildToken",
            "\"made-in-the-panel\"",
            new PlayerId(7),
            Ct
        );

        var said = await ApplyAsync("{}");

        _settings.Live<ClientUpdateConfig>().BuildToken.Should().Be("of-the-file");
        said.Should().NotContain("made-in-the-panel").And.NotContain("of-the-file");
    }

    [Fact]
    public async Task OnlyItsAddresses_LeaveWhatThePanelSaysOfTheRest()
    {
        const string name = "Turbo:Web:HotelName";
        await _settings.Settings.SaveAsync(SITE, "\"https://old.example\"", new PlayerId(7), Ct);
        await _settings.Settings.SaveAsync(name, "\"Of the panel\"", new PlayerId(7), Ct);

        await ApplyAsync("{}", onlyAddresses: true);

        _settings.Live<WebConfig>().SiteUrl.Should().Be("https://example.com");
        _settings.Live<WebConfig>().HotelName.Should().Be("Of the panel");
    }

    [Fact]
    public async Task AHotelThatMoved_TakesItsClientsAddressesAndItsAssetHostAlong()
    {
        await _assets.Publishing.CreateTargetAsync(
            new AssetPublishTargetEdit
            {
                Name = "Live",
                Protocol = AssetPublishProtocol.Folder,
                RemotePath = _assets.TargetFolder,
                PublicUrl = "https://assets.old.example",
                CloudflareZoneId = new string('a', 32),
                CloudflareToken = "secret-token",
            },
            Ct
        );
        var before = await TargetAsync();
        await _services
            .GetRequiredService<IGamedataVariableService>()
            .SetAsync(
                new Dictionary<string, string>
                {
                    [ClientBundleVariables.FURNITURE] =
                        "\"https://assets.old.example/bundled/furniture/%libname%.nitro\"",
                    [ClientAddressVariables.PREVIEW_ORIGINS] = "[\"https://admin.old.example\"]",
                },
                "As it was",
                new PlayerId(7),
                Ct
            );

        await ApplyAsync(
            """
            {
                "gameUrl": "wss://example.com/ws",
                "assetsUrl": "https://assets.example.com",
                "moved": { "https://admin.old.example": "https://admin.example.com" }
            }
            """,
            onlyAddresses: true
        );

        var variables = await VariablesAsync();
        variables[ClientBundleVariables.FURNITURE]
            .Should()
            .Be("\"https://assets.example.com/bundled/furniture/%libname%.nitro\"");
        variables[ClientAddressVariables.PREVIEW_ORIGINS]
            .Should()
            .Be("[\"https://admin.example.com\"]", "the old panel is gone");
        variables[ClientAddressVariables.SOCKET].Should().Be("\"wss://example.com/ws\"");
        var after = await TargetAsync();
        after.PublicUrl.Should().Be("https://assets.example.com");
        after.Should().BeEquivalentTo(before, x => x.Excluding(t => t.PublicUrl));
    }

    [Fact]
    public async Task TheClientIsToldWhereToConnect_AndThatThePanelMayFrameIt_Once()
    {
        const string hotel = """{ "gameUrl": "wss://play.example.com/ws" }""";

        await ApplyAsync(hotel);
        await ApplyAsync(hotel);

        var variables = await VariablesAsync();
        variables[ClientAddressVariables.SOCKET].Should().Be("\"wss://play.example.com/ws\"");
        JsonSerializer
            .Deserialize<string[]>(variables[ClientAddressVariables.PREVIEW_ORIGINS])
            .Should()
            .ContainSingle(x => x == "https://admin.example.com");
        variables[ClientAddressVariables.GROUP_BADGE]
            .Should()
            .Be("\"https://imager.example.com/badge/%badgedata%.gif\"");
        variables[ClientAddressVariables.GROUP_BADGE_IMAGE]
            .Should()
            .Be("\"https://imager.example.com/badge/%imagerdata%.gif\"");
    }

    [Fact]
    public async Task AGameAddressTheClientCannotConnectTo_IsRefused()
    {
        var apply = () => ApplyAsync("""{ "gameUrl": "https://play.example.com/ws" }""");

        (await apply.Should().ThrowAsync<ArgumentException>()).WithMessage("*wss://*");
        (await VariablesAsync()).Should().NotContainKey(ClientAddressVariables.SOCKET);
    }

    [Fact]
    public async Task AnAssetFolder_IsPublishedTo_FromThePanel()
    {
        var said = await ApplyAsync(
            JsonSerializer.Serialize(
                new
                {
                    assets = new
                    {
                        protocol = "folder",
                        folder = _assets.TargetFolder,
                        publicUrl = "https://assets.example.com",
                    },
                }
            )
        );

        said.Should().Contain("The artwork is published to https://assets.example.com");
        var target = await TargetAsync();
        target.Protocol.Should().Be(AssetPublishProtocol.Folder);
        target.RemotePath.Should().Be(_assets.TargetFolder);
    }

    [Fact]
    public async Task AskedAgain_TheAssetHostKeepsWhatTheScriptDoesNotAsk()
    {
        await _assets.Publishing.CreateTargetAsync(
            new AssetPublishTargetEdit
            {
                Name = "Live",
                Protocol = AssetPublishProtocol.Sftp,
                Host = "127.0.0.1",
                Port = TestPorts.Free(),
                User = "turbo",
                Password = "secret-word",
                RemotePath = "/var/www",
                PublicUrl = "https://assets.example.com",
                CloudflareZoneId = new string('a', 32),
                CloudflareToken = "secret-token",
            },
            Ct
        );
        var before = await TargetAsync();

        var said = await ApplyAsync(
            $$"""
            {
                "assets": {
                    "protocol": "sftp",
                    "host": "127.0.0.1",
                    "port": {{before.Port}},
                    "user": "turbo",
                    "folder": "/var/www/assets",
                    "publicUrl": "https://assets.example.com"
                }
            }
            """
        );

        // Nothing listens there: it is kept all the same, and said.
        said.Should().Contain("can't be reached").And.NotContain("secret");
        var after = await TargetAsync();
        after.RemotePath.Should().Be("/var/www/assets");
        after.Should().BeEquivalentTo(before, x => x.Excluding(t => t.RemotePath));
    }

    private async Task<string> ApplyAsync(string json, bool onlyAddresses = false)
    {
        var file = Path.Combine(_folder, "hotel.json");
        await File.WriteAllTextAsync(file, json, Ct);
        using var output = new StringWriter();

        await SetupHotel.ApplyAsync(
            _services,
            await SetupHotelFile.ReadAsync(file, Ct),
            onlyAddresses,
            new SetupConsole(TextReader.Null, output),
            Ct
        );

        return output.ToString();
    }

    private async Task<Dictionary<string, string>> VariablesAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db.GamedataVariables.ToDictionaryAsync(x => x.Key, x => x.Value, Ct);
    }

    private async Task<AssetPublishTargetEntity> TargetAsync()
    {
        await using var db = await _assets.Db.CreateDbContextAsync(Ct);

        return await db.AssetPublishTargets.AsNoTracking().SingleAsync(Ct);
    }

    private static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AdminConfig>(configuration.GetSection(AdminConfig.SECTION_NAME));
        services.Configure<WebConfig>(configuration.GetSection(WebConfig.SECTION_NAME));
        services.Configure<GamedataConfig>(configuration.GetSection(GamedataConfig.SECTION_NAME));
        services.Configure<ClientUpdateConfig>(
            configuration.GetSection(ClientUpdateConfig.SECTION_NAME)
        );
    }

    /// <summary>The options as the settings have them now, as the host's own monitor gives them.</summary>
    private sealed class LiveOptions<T>(Func<T> now) : IOptionsMonitor<T>
    {
        public T CurrentValue => now();

        public T Get(string? name) => now();

        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
