using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Contracts.Plugins;
using Turbo.Gamedata.Api;
using Turbo.Gamedata.ClientModules;
using Turbo.Gamedata.Configuration;
using Turbo.Messages.Registry;
using Turbo.Networking.Extensions;
using Turbo.PacketHandlers.Turbo;
using Turbo.Plugins;
using Turbo.Plugins.ClientBuild;
using Turbo.Plugins.Configuration;
using Turbo.Primitives.Availability;
using Turbo.Primitives.ClientModules;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Messages.Incoming.Turbo;
using Turbo.Primitives.Messages.Outgoing.Turbo;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Capabilities;
using Turbo.Primitives.Players;
using Turbo.Primitives.Plugins;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// <c>client.modules</c>: a plugin declares a module the server builds from its sources, the
/// server works out its address and SHA-256 and tells every client that asked, again when the
/// plugin goes, and the gamedata host serves it and its <c>wwwroot/</c>, cached for good by their
/// hash. A client that never asks is told nothing. How the module is built:
/// <see cref="ClientModuleBuildTests"/>.
/// </summary>
public sealed class ClientModuleTests : IAsyncDisposable
{
    private const int PLAYER = 10;
    private const string SCRIPT = "export default { activate() {}, deactivate() {} };\n";

    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-client-modules-" + Guid.NewGuid().ToString("N")
    );
    private readonly Fakes _fakes = new();
    private readonly TestOptionsMonitor<GamedataConfig> _config = new(new GamedataConfig());
    private readonly ClientModuleRegistry _registry;
    private GamedataServer? _server;

    public ClientModuleTests()
    {
        Directory.CreateDirectory(_folder);

        _registry = new ClientModuleRegistry(_config, NullLogger<ClientModuleRegistry>.Instance);
        _fakes.Handlers["GetOnlinePlayerIds"] = _ =>
            (IReadOnlyCollection<PlayerId>)new List<PlayerId> { PLAYER };
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
        {
            await _server.StopAsync(CancellationToken.None);
            await _server.DisposeAsync();
        }

        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static string Sha(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>The hello plugin on disk: it registers its module and never takes it away itself.</summary>
    private void WriteHelloPlugin()
    {
        PluginBuilder.Write(_folder, "hello", HELLO);

        var sources = Path.Combine(_folder, "hello", "client", "src");

        Directory.CreateDirectory(sources);
        File.WriteAllText(Path.Combine(sources, "index.ts"), SCRIPT);
    }

    private PluginManager Manager() =>
        new(
            new ServiceCollection()
                .AddSingleton<IClientModuleDirectory>(_registry)
                .BuildServiceProvider(),
            new AssemblyProcessor([]),
            Options.Create(new PluginConfig { PluginFolderPath = _folder }),
            NullLogger<PluginManager>.Instance
        );

    private List<TurboClientModulesMessage> Sent() =>
        [.. _fakes.SentToPlayer<TurboClientModulesMessage>(PLAYER)];

    [Fact]
    public async Task A_plugins_module_is_sent_to_everyone_online_with_its_hash_and_taken_away_when_it_unloads()
    {
        WriteHelloPlugin();

        var broadcast = new ClientModuleBroadcast(
            _registry,
            _fakes.Create<Orleans.IGrainFactory>(),
            _fakes.Create<ISessionGateway>(),
            NullLogger<ClientModuleBroadcast>.Instance
        );
        await broadcast.StartAsync(Ct);

        var manager = Manager();

        await manager.LoadAllAsync(ct: Ct);

        var status = manager.Snapshot().Single();
        status.State.Should().Be(PluginStateType.Loaded, status.Error);

        var hash = Convert.ToHexStringLower(
            SHA256.HashData(
                await File.ReadAllBytesAsync(_registry.FindFile("hello", "hello.js")!, Ct)
            )
        );
        var module = Sent().Should().ContainSingle().Which.Modules.Should().ContainSingle().Which;

        module
            .Should()
            .Be(
                new ClientModuleSnapshot
                {
                    Key = "hello",
                    Url = $"/gamedata/plugins/hello/hello.js?v={hash[..16]}",
                    Version = "1.0.0",
                    Sha256 = hash,
                }
            );

        await manager.UnloadAllAsync(Ct);

        _registry.Modules.Should().BeEmpty("unloading the plugin takes its module away");
        Sent().Should().HaveCount(2).And.Subject.Last().Modules.Should().BeEmpty();

        await broadcast.StopAsync(Ct);
    }

    [Fact]
    public async Task A_plugin_without_a_module_has_its_wwwroot_src_served_while_it_is_loaded()
    {
        // A theme: files its variables name, no module.
        PluginBuilder.Write(_folder, "theme", THEME);

        var wwwroot = Path.Combine(_folder, "theme", "wwwroot");

        Directory.CreateDirectory(Path.Combine(wwwroot, "src"));
        await File.WriteAllTextAsync(
            Path.Combine(wwwroot, "src", "habbo-room-ui-com.nitro"),
            "library",
            Ct
        );
        // Beside src/, not in it: the hotel's to read, never served.
        await File.WriteAllTextAsync(Path.Combine(wwwroot, "notes.txt"), "private", Ct);

        var manager = Manager();
        var http = await StartServerAsync();

        await manager.LoadAllAsync(ct: Ct);

        manager.Snapshot().Single().State.Should().Be(PluginStateType.Loaded);
        _registry.Modules.Should().BeEmpty("clients are sent no module for it");

        _registry
            .AddressOf("theme", "habbo-room-ui-com.nitro")
            .Should()
            .StartWith("/gamedata/plugins/theme/habbo-room-ui-com.nitro?v=");

        using (
            var file = await http.GetAsync("/gamedata/plugins/theme/habbo-room-ui-com.nitro", Ct)
        )
        {
            file.StatusCode.Should().Be(HttpStatusCode.OK);
            (await file.Content.ReadAsStringAsync(Ct)).Should().Be("library");
        }

        foreach (
            var path in new[]
            {
                "notes.txt",
                "src/habbo-room-ui-com.nitro",
                "..%2Fnotes.txt",
                "..%2Fmanifest.json",
            }
        )
        {
            using var none = await http.GetAsync($"/gamedata/plugins/theme/{path}", Ct);

            none.StatusCode.Should().Be(HttpStatusCode.NotFound, path);
        }

        await manager.UnloadAllAsync(Ct);

        using var gone = await http.GetAsync("/gamedata/plugins/theme/habbo-room-ui-com.nitro", Ct);

        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_plugins_patch_file_is_served_under_patches_by_its_hash_and_its_relative_pictures_load_from_its_src()
    {
        PluginBuilder.Write(_folder, "theme", THEME);

        var wwwroot = Path.Combine(_folder, "theme", "wwwroot");
        var file = Path.Combine(wwwroot, "template-patches.json");
        // As an author's editor writes it: a byte order mark, a comment and a trailing comma, a picture
        // by its path in wwwroot/src/.
        const string PATCHES = """
            // The purse's help button, drawn with the theme's tab.
            { "patches": [ { "template": "habbo-toolbar-com/purse_xml", "ops": [
                { "element": "help_button", "bind": { "asset": "styles/tab0.png" } } ] }, ] }
            """;

        Directory.CreateDirectory(Path.Combine(wwwroot, "src", "styles"));
        Directory.CreateDirectory(Path.Combine(wwwroot, "src", "patches"));
        await File.WriteAllTextAsync(file, PATCHES, new UTF8Encoding(true), Ct);
        await File.WriteAllTextAsync(Path.Combine(wwwroot, "src", "styles", "tab0.png"), "tab", Ct);
        await File.WriteAllTextAsync(
            Path.Combine(wwwroot, "src", "patches", "note.png"),
            "note",
            Ct
        );

        var manager = Manager();
        var http = await StartServerAsync();

        await manager.LoadAllAsync(ct: Ct);

        var url = _registry.PatchesAddressOf("theme", wwwroot)!;

        url.Should()
            .Be(
                $"/gamedata/plugins/theme/patches/{Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(file, Ct)))[..16]}"
            );

        JsonElement served;

        using (var patches = await http.GetAsync(url, Ct))
        {
            patches.StatusCode.Should().Be(HttpStatusCode.OK);
            patches.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
            patches.Headers.CacheControl!.ToString().Should().Contain("immutable");
            served = JsonDocument.Parse(await patches.Content.ReadAsStringAsync(Ct)).RootElement;
        }

        served
            .GetProperty("patches")[0]
            .GetProperty("template")
            .GetString()
            .Should()
            .Be(
                "habbo-toolbar-com/purse_xml",
                "the file is read as strict JSON, its mark and comment gone"
            );

        // A relative asset as the client reads it: against the base the file names, read against its address.
        var at = new Uri(http.BaseAddress!, url);
        var picture = new Uri(
            new Uri(at, served.GetProperty("base").GetString()!),
            "styles/tab0.png"
        );

        picture
            .AbsolutePath.Should()
            .Be("/gamedata/plugins/theme/styles/tab0.png", "where its files are");

        using (var tab = await http.GetAsync(picture, Ct))
            (await tab.Content.ReadAsStringAsync(Ct))
                .Should()
                .Be("tab", "the file of its wwwroot/src/");

        // The patch file is served at patches/<hash> only: it is beside src/, not in it.
        using (var plain = await http.GetAsync("/gamedata/plugins/theme/template-patches.json", Ct))
            plain.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Variables loaded before the file changed name an older hash: the file as it is, not cached for good.
        using (
            var stale = await http.GetAsync("/gamedata/plugins/theme/patches/0000000000000000", Ct)
        )
        {
            stale.StatusCode.Should().Be(HttpStatusCode.OK);
            stale.Headers.CacheControl!.NoCache.Should().BeTrue();
        }

        // A file of its own wwwroot/src/patches/ is served there as any other of its files.
        using (var note = await http.GetAsync("/gamedata/plugins/theme/patches/note.png", Ct))
            (await note.Content.ReadAsStringAsync(Ct)).Should().Be("note");

        // A file naming its own base keeps it.
        const string ELSEWHERE = """{ "base": "https://cdn.example.com/theme/", "patches": [] }""";

        await File.WriteAllTextAsync(file, ELSEWHERE, Ct);

        using (var own = await http.GetAsync(_registry.PatchesAddressOf("theme", wwwroot), Ct))
            JsonDocument
                .Parse(await own.Content.ReadAsStringAsync(Ct))
                .RootElement.GetProperty("base")
                .GetString()
                .Should()
                .Be("https://cdn.example.com/theme/");

        await manager.UnloadAllAsync(Ct);

        using var gone = await http.GetAsync(url, Ct);

        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public void The_address_starts_with_the_hotels_public_gamedata_address_when_it_has_one()
    {
        _config.Set(new GamedataConfig { PublicUrl = "https://gamedata.example.com/" });
        using var _ = Add("hello", "sub/hello world.js");

        _registry
            .Modules.Single()
            .Url.Should()
            .Be(
                $"https://gamedata.example.com/gamedata/plugins/hello/sub/hello%20world.js?v={Sha(SCRIPT)[..16]}"
            );
    }

    [Fact]
    public void A_module_is_refused_outside_its_folder_under_another_plugins_key_or_without_a_plugin()
    {
        WriteHelloPlugin();

        var manifest = new PluginManifest
        {
            Name = "hello",
            Key = "hello",
            Version = "1.0.0",
            Author = "Staff",
        };
        using var plugin = new PluginClientModules(
            _registry,
            manifest,
            Path.Combine(_folder, "hello"),
            new PluginClientBuilder(Path.Combine(_folder, PluginClientBuilder.CACHE_FOLDER))
        );
        var root = Path.Combine(_folder, "hello", "wwwroot");

        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "hello.js"), SCRIPT);

        var outside = () => plugin.Register("hello", "../manifest.json");
        var prebuilt = () => plugin.Register("hello", "wwwroot/hello.js");
        var missing = () => plugin.Register("hello", "client/src/nope.ts");
        var other = () => plugin.Register("other", "client/src/index.ts");
        var core = () => _registry.Register("hello", "client/src/index.ts");

        outside.Should().Throw<ArgumentException>();
        prebuilt
            .Should()
            .Throw<ArgumentException>()
            .WithMessage("*.ts or .tsx file under client/src*");
        missing.Should().Throw<ArgumentException>();
        other.Should().Throw<ArgumentException>().WithMessage("*own key, hello*");
        core.Should().Throw<InvalidOperationException>();

        using var registration = plugin.Register("hello", "client/src/index.ts");
        var twice = () => plugin.Register("hello", "client/src/index.ts");

        twice.Should().Throw<InvalidOperationException>();
        File.WriteAllText(Path.Combine(root, ".env"), "secret");
        _registry.FindFile("hello", ".env").Should().BeNull();
        _registry.FindFile("hello", "../manifest.json").Should().BeNull();
        _registry.FindFile("hello", "..%2Fmanifest.json").Should().BeNull();
        _registry.FindFile("other", "hello.js").Should().BeNull();
        _registry
            .FindFile("hello", "hello.js")
            .Should()
            .StartWith(
                Path.Combine(_folder, PluginClientBuilder.CACHE_FOLDER, "hello"),
                "the module served is the one the server built, not wwwroot/hello.js"
            );
    }

    [Fact]
    public async Task The_gamedata_host_serves_a_modules_files_to_any_site_cached_for_good_by_hash()
    {
        using var registration = Add("hello", "hello.js");
        var source = Path.Combine(_folder, "hello", "wwwroot", "src");

        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "icon.png"), "png", Ct);
        await File.WriteAllTextAsync(Path.Combine(source, "prebuilt.js"), "export {};", Ct);
        // Beside src/, not in it: never served.
        await File.WriteAllTextAsync(
            Path.Combine(_folder, "hello", "wwwroot", "readme.txt"),
            "notes",
            Ct
        );
        var http = await StartServerAsync();
        var url = _registry.Modules.Single().Url;

        using var entry = await http.GetAsync(url, Ct);

        entry.StatusCode.Should().Be(HttpStatusCode.OK);
        entry.Content.Headers.ContentType!.MediaType.Should().Be("text/javascript");
        entry.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
        entry.Headers.CacheControl!.ToString().Should().Contain("immutable");
        (await entry.Content.ReadAsStringAsync(Ct)).Should().Be(SCRIPT);

        url.Should().StartWith("/gamedata/plugins/hello/hello.js?v=");

        // What the module loads beside it is asked for again each time, answered 304 while the same.
        using var icon = await http.GetAsync(
            new Uri(new Uri(http.BaseAddress!, url), "icon.png"),
            Ct
        );

        icon.StatusCode.Should().Be(HttpStatusCode.OK);
        icon.Headers.CacheControl!.NoCache.Should().BeTrue();

        using var again = new HttpRequestMessage(
            HttpMethod.Get,
            "/gamedata/plugins/hello/icon.png"
        );
        again.Headers.IfNoneMatch.Add(icon.Headers.ETag!);
        using var notModified = await http.SendAsync(again, Ct);

        notModified.StatusCode.Should().Be(HttpStatusCode.NotModified);

        using var stale = await http.GetAsync("/gamedata/plugins/hello/hello.js?v=0000", Ct);

        stale
            .Headers.CacheControl!.NoCache.Should()
            .BeTrue("an old version's address is not cached for good");

        foreach (
            var path in new[]
            {
                "hello/..%2F..%2Fhello%2Fmanifest.json",
                "hello/missing.js",
                "other/hello.js",
                // No JavaScript from a wwwroot: the module the server built is the only code.
                "hello/prebuilt.js",
                // Only wwwroot/src/ is served.
                "hello/readme.txt",
                "hello/..%2Freadme.txt",
            }
        )
        {
            using var none = await http.GetAsync("/gamedata/plugins/" + path, Ct);

            none.StatusCode.Should().Be(HttpStatusCode.NotFound, path);
        }

        using var post = await http.PostAsync(url, new StringContent(""), Ct);

        post.IsSuccessStatusCode.Should().BeFalse("the files are only read");
    }

    [Fact]
    public async Task A_client_that_asks_for_client_modules_is_sent_them_and_one_that_does_not_is_sent_nothing()
    {
        using var registration = Add("hello", "hello.js");

        await CapabilitiesAsync(ClientCapabilities.LIVE_NOTICES);

        Sent().Should().BeEmpty();

        await CapabilitiesAsync(ClientCapabilities.CLIENT_MODULES);

        Sent().Should().ContainSingle().Which.Modules.Select(x => x.Key).Should().Equal("hello");
        // The presence drops it for a session that did not accept the extension, a later change too.
        new TurboClientModulesMessage { Modules = [] }
            .Capability.Should()
            .Be(ClientCapabilities.CLIENT_MODULES);
        ClientCapabilities.SUPPORTED.Should().Contain(ClientCapabilities.CLIENT_MODULES, 1);
    }

    [Fact]
    public void The_list_is_written_as_the_client_reads_it()
    {
        var packet = PacketHarness.Encode(
            new TurboClientModulesMessage
            {
                Modules =
                [
                    new ClientModuleSnapshot
                    {
                        Key = "hello",
                        Url = "/gamedata/plugins/hello/hello.js?v=abc",
                        Version = "1.0.0",
                        Sha256 = "abc",
                    },
                ],
            }
        );

        packet.Header.Should().Be(19909);
        packet.PopInt().Should().Be(1);
        packet.PopString().Should().Be("hello");
        packet.PopString().Should().Be("/gamedata/plugins/hello/hello.js?v=abc");
        packet.PopString().Should().Be("1.0.0");
        packet.PopString().Should().Be("abc");
        packet.End.Should().BeTrue();
    }

    /// <summary>A module as if built: <see cref="SCRIPT"/> served as <paramref name="entry"/>.</summary>
    private IDisposable Add(string key, string entry)
    {
        var root = Path.Combine(_folder, key, "wwwroot");
        var built = Path.Combine(_folder, "built", key, $"{key}.js");

        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.GetDirectoryName(built)!);
        File.WriteAllText(built, SCRIPT);

        return _registry.Add(new ClientModuleSource(key, "1.0.0", root, entry, built));
    }

    private async Task<HttpClient> StartServerAsync()
    {
        var port = TestPorts.Free();

        _server = new GamedataServer(
            new ServiceCollection()
                .AddSingleton(_fakes.Create<IGamedataFileService>())
                .AddSingleton<IClientModuleDirectory>(_registry)
                .BuildServiceProvider(),
            Options.Create(new GamedataConfig { Enabled = true, Url = $"http://127.0.0.1:{port}" }),
            NullLoggerFactory.Instance,
            NullLogger<GamedataServer>.Instance
        );

        await _server.StartAsync(Ct);

        return new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
    }

    private async Task CapabilitiesAsync(string capability)
    {
        var handler = new TurboClientCapabilitiesMessageHandler(
            _fakes.Create<Orleans.IGrainFactory>(),
            new ExtensionPacketRegistry(),
            _fakes.Create<ICommandTreeService>(),
            _fakes.Create<IHotelCountdownNotice>(),
            _registry,
            _fakes.Create<Turbo.Primitives.Plugins.Messages.IPluginMessageDirectory>()
        );

        await handler.HandleAsync(
            new TurboClientCapabilitiesMessage
            {
                Build = string.Empty,
                Capabilities = [new ClientCapabilitySnapshot { Name = capability, Version = 1 }],
            },
            new MessageContext(_fakes.Create<ISessionContext>("session"), PLAYER, -1),
            Ct
        );
    }

    private const string HELLO = """
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.Extensions.DependencyInjection;
        using Turbo.Contracts.Plugins;
        using Turbo.Contracts.Plugins.Exports;
        using Turbo.Primitives.ClientModules;

        public sealed class HelloPlugin : ITurboPlugin
        {
            public string Key => "hello";
            public string Version => "1.0.0";
            public void ConfigureServices(IServiceCollection services, PluginManifest manifest) { }

            public Task StartAsync(IServiceProvider services, CancellationToken ct)
            {
                services.GetRequiredService<IHostServices>()
                    .GetRequiredService<IClientModuleRegistry>()
                    .Register("hello", "client/src/index.ts");

                return Task.CompletedTask;
            }

            public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
            public Task BindExportsAsync(IExportBinder binder, IServiceProvider services) => Task.CompletedTask;
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
        """;

    private const string THEME = """
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.Extensions.DependencyInjection;
        using Turbo.Contracts.Plugins;
        using Turbo.Contracts.Plugins.Exports;

        public sealed class ThemePlugin : ITurboPlugin
        {
            public string Key => "theme";
            public string Version => "1.0.0";
            public void ConfigureServices(IServiceCollection services, PluginManifest manifest) { }
            public Task StartAsync(IServiceProvider services, CancellationToken ct) => Task.CompletedTask;
            public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
            public Task BindExportsAsync(IExportBinder binder, IServiceProvider services) => Task.CompletedTask;
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
        """;
}
