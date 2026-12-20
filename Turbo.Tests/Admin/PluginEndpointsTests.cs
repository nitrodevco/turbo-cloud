using System.Collections.Immutable;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.ClientModules;
using Turbo.Gamedata.Configuration;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Content;
using Turbo.Plugins.Data;
using Turbo.Plugins.Sources;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.ClientModules;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Runtime.GitHub;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The panel's Plugins page (<c>/api/admin/plugins</c>) over the real plugin manager and a plugin
/// folder on disk: staff with <c>admin.plugins.view</c> list the plugins; reloading, rescanning
/// and turning one off or on need <c>admin.plugins.manage</c>, and turning one off lasts across a
/// restart; installing a package needs <c>admin.plugins.install</c> and the upload switch, and a
/// package whose manifest is wrong changes nothing on disk. Every action, refused ones too, is in
/// the command log.
/// </summary>
public sealed class PluginEndpointsTests : IAsyncDisposable
{
    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly HttpClient _client = new();
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-plugins-" + Guid.NewGuid().ToString("N")
    );
    private readonly int _port;
    private readonly IHostedService _server;

    /// <summary>The one kind of content this hotel's plugins can bring.</summary>
    private readonly NotesContentSection _notes = new();

    private PluginAdministration _plugins;
    private PluginSources _sources = null!;
    private bool _uploadEnabled = true;

    /// <summary>The nodes the staff member holds.</summary>
    private Func<string, bool> _holds = _ => true;

    public PluginEndpointsTests()
    {
        Directory.CreateDirectory(_folder);

        _port = TestPorts.Free();

        _fakes.Handlers["GetSessionAsync"] = _ =>
            Task.FromResult<AdminSessionSnapshot?>(
                new AdminSessionSnapshot
                {
                    PlayerId = 1,
                    ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
                }
            );
        _fakes.Handlers["HasAsync"] = call => Task.FromResult(_holds((string)call.Args[0]!));
        _fakes.Handlers["CreateDbContextAsync"] = _ => _db.CreateDbContextAsync();

        _plugins = Restart();

        // The endpoints reach the plugins through the interface the host registers.
        _fakes.Handlers["get_UploadEnabled"] = _ => _plugins.UploadEnabled;
        _fakes.Handlers["get_MaxUploadBytes"] = _ => _plugins.MaxUploadBytes;
        _fakes.Handlers["List"] = call =>
            call.Interface == typeof(IPluginSources) ? _sources.List() : _plugins.List();
        _fakes.Handlers["VersionsOf"] = call => _plugins.VersionsOf((string)call.Args[0]!);
        _fakes.Handlers["ContributionsOf"] = call =>
            _plugins.ContributionsOf((string)call.Args[0]!);
        _fakes.Handlers["RollbackAsync"] = call =>
            _plugins.RollbackAsync(
                (string)call.Args[0]!,
                (string)call.Args[1]!,
                (Func<PluginPackage, string?>)call.Args[2]!,
                (PluginContentOptions)call.Args[3]!,
                Ct
            );
        _fakes.Handlers["PlanRollbackAsync"] = call =>
            _plugins.PlanRollbackAsync(
                (string)call.Args[0]!,
                (string)call.Args[1]!,
                (Func<PluginPackage, string?>)call.Args[2]!,
                (PluginContentOptions)call.Args[3]!,
                Ct
            );
        _fakes.Handlers["get_ContentSections"] = _ => _plugins.ContentSections;
        _fakes.Handlers["ContentKeysAsync"] = call =>
            _plugins.ContentKeysAsync((string)call.Args[0]!, Ct);
        _fakes.Handlers["ContentOfAsync"] = call =>
            _plugins.ContentOfAsync((string)call.Args[0]!, Ct);
        _fakes.Handlers["InstallContentAsync"] = call =>
            _plugins.InstallContentAsync(
                (string)call.Args[0]!,
                (Func<PluginPackage, string?>)call.Args[1]!,
                (PluginContentOptions)call.Args[2]!,
                (bool)call.Args[3]!,
                Ct
            );
        _fakes.Handlers["get_AllowedOwners"] = _ => _sources.AllowedOwners;
        _fakes.Handlers["get_CheckMinutes"] = _ => _sources.CheckMinutes;
        _fakes.Handlers["get_Job"] = _ => _sources.Job;
        _fakes.Handlers["Add"] = call =>
            _sources.Add((PluginSourceInput)call.Args[0]!, (int)call.Args[1]!);
        _fakes.Handlers["Edit"] = call =>
            _sources.Edit((string)call.Args[0]!, (PluginSourceInput)call.Args[1]!);
        _fakes.Handlers["RescanAsync"] = _ => _plugins.RescanAsync(Ct);
        _fakes.Handlers["ReloadAsync"] = call => _plugins.ReloadAsync((string)call.Args[0]!, Ct);
        _fakes.Handlers["SetEnabledAsync"] = call =>
            _plugins.SetEnabledAsync((string)call.Args[0]!, (bool)call.Args[1]!, Ct);
        _fakes.Handlers["InstallAsync"] = call =>
            _plugins.InstallAsync(
                (Stream)call.Args[0]!,
                (Func<PluginPackage, string?>)call.Args[1]!,
                (PluginContentOptions)call.Args[2]!,
                Ct
            );
        _fakes.Handlers["PlanInstallAsync"] = call =>
            _plugins.PlanInstallAsync(
                (Stream)call.Args[0]!,
                (Func<PluginPackage, string?>)call.Args[1]!,
                (PluginContentOptions)call.Args[2]!,
                Ct
            );
        _fakes.Handlers["PlanUninstallAsync"] = call =>
            _plugins.PlanUninstallAsync((string)call.Args[0]!, Ct);
        _fakes.Handlers["UninstallAsync"] = call =>
            _plugins.UninstallAsync(
                (string)call.Args[0]!,
                (PluginUninstallMode)call.Args[1]!,
                (PlayerId)call.Args[2]!,
                Ct
            );
        _fakes.Handlers["ExportDataAsync"] = call =>
            _plugins.ExportDataAsync((string)call.Args[0]!, (Stream)call.Args[1]!, Ct);

        (_server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{_port}",
            _fakes,
            NullLoggerFactory.Instance
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.StopAsync(CancellationToken.None);
        _db.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Staff_without_the_view_node_cannot_list_plugins()
    {
        _holds = node => node == PermissionNodes.Admin.PANEL;
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Get, "/api/admin/plugins"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_plugin_on_disk_is_listed_with_its_manifest_and_why_it_did_not_load()
    {
        WritePlugin("sample", "Sample Plugin");
        await _plugins.RescanAsync(Ct);
        await _server.StartAsync(Ct);

        var list = await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/plugins"));
        var plugin = list.GetProperty("plugins").EnumerateArray().Single();

        plugin.GetProperty("key").GetString().Should().Be("sample");
        plugin.GetProperty("name").GetString().Should().Be("Sample Plugin");
        plugin.GetProperty("version").GetString().Should().Be("1.2.3");
        plugin.GetProperty("author").GetString().Should().Be("Staff");
        plugin.GetProperty("folder").GetString().Should().Be("sample");
        plugin.GetProperty("state").GetString().Should().Be("failed");
        plugin.GetProperty("error").GetString().Should().NotBeNullOrEmpty();
        list.GetProperty("canManage").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task The_inspector_lists_a_plugin_s_contributions_for_staff_who_may_only_view()
    {
        _holds = node => node is PermissionNodes.Admin.PANEL or PermissionNodes.Admin.PLUGINS_VIEW;
        WritePlugin("sample", "Sample Plugin");
        await _plugins.RescanAsync(Ct);
        await _server.StartAsync(Ct);

        var inspected = await JsonAsync(
            await SendAsync(HttpMethod.Get, "/api/admin/plugins/sample/contributions")
        );

        inspected.GetProperty("key").GetString().Should().Be("sample");
        inspected.GetProperty("state").GetString().Should().Be("failed");
        inspected.GetProperty("error").GetString().Should().NotBeNullOrEmpty();
        inspected.GetProperty("items").ValueKind.Should().Be(JsonValueKind.Array);
        inspected.GetProperty("clientIssues").ValueKind.Should().Be(JsonValueKind.Array);
        (await SendAsync(HttpMethod.Get, "/api/admin/plugins/nothere/contributions"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_folder_whose_manifest_is_unreadable_is_listed_as_failed()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "broken"));
        await File.WriteAllTextAsync(Path.Combine(_folder, "broken", "manifest.json"), "{", Ct);
        await _plugins.RescanAsync(Ct);
        await _server.StartAsync(Ct);

        var plugin = (await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/plugins")))
            .GetProperty("plugins")
            .EnumerateArray()
            .Single();

        plugin.GetProperty("key").GetString().Should().Be("broken");
        plugin.GetProperty("name").ValueKind.Should().Be(JsonValueKind.Null);
        plugin.GetProperty("state").GetString().Should().Be("failed");
    }

    [Fact]
    public async Task Staff_who_may_only_view_change_nothing_and_the_refusal_is_logged()
    {
        WritePlugin("sample", "Sample Plugin");
        _holds = node => node != PermissionNodes.Admin.PLUGINS_MANAGE;
        await _server.StartAsync(Ct);

        var list = await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/plugins"));
        list.GetProperty("canManage").GetBoolean().Should().BeFalse();
        list.GetProperty("canInstall").GetBoolean().Should().BeFalse();

        foreach (var path in new[] { "sample/disable", "sample/enable", "sample/reload", "rescan" })
            (await SendAsync(HttpMethod.Post, $"/api/admin/plugins/{path}"))
                .StatusCode.Should()
                .Be(HttpStatusCode.Forbidden);

        File.Exists(Path.Combine(_folder, PluginStateFile.FILE_NAME)).Should().BeFalse();
        Log()
            .Should()
            .Equal([
                ("disable sample", "refused"),
                ("enable sample", "refused"),
                ("reload sample", "refused"),
                ("rescan", "refused"),
            ]);
    }

    [Fact]
    public async Task A_plugin_turned_off_stays_off_after_a_restart_until_turned_on()
    {
        WritePlugin("sample", "Sample Plugin");
        await _server.StartAsync(Ct);

        var off = await SendAsync(HttpMethod.Post, "/api/admin/plugins/sample/disable");

        off.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonAsync(off))
            .GetProperty("plugin")
            .GetProperty("state")
            .GetString()
            .Should()
            .Be("disabled");

        // A restart: a new manager reads the folder and the state file, as the host does at start.
        _plugins = Restart();
        await _plugins.RescanAsync(Ct);

        var listed = (await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/plugins")))
            .GetProperty("plugins")
            .EnumerateArray()
            .Single();
        listed.GetProperty("state").GetString().Should().Be("disabled");
        listed.GetProperty("error").ValueKind.Should().Be(JsonValueKind.Null);

        var reload = await SendAsync(HttpMethod.Post, "/api/admin/plugins/sample/reload");
        reload.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // Turned on, it is loaded again: this one's assembly is not a real one, so the load fails
        // and says why, but it is no longer off.
        var on = await SendAsync(HttpMethod.Post, "/api/admin/plugins/sample/enable");

        on.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await JsonAsync(on))
            .GetProperty("plugin")
            .GetProperty("state")
            .GetString()
            .Should()
            .Be("failed");
        _plugins = Restart();
        await _plugins.RescanAsync(Ct);
        _plugins.List().Single().State.Should().Be(Turbo.Primitives.Plugins.PluginStateType.Failed);

        Log()
            .Should()
            .Equal([
                ("disable sample", "completed"),
                ("reload sample", "failed"),
                ("enable sample", "failed"),
            ]);
    }

    [Fact]
    public async Task An_unknown_plugin_is_not_found()
    {
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Post, "/api/admin/plugins/nothing/disable"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);
        File.Exists(Path.Combine(_folder, PluginStateFile.FILE_NAME)).Should().BeFalse();
    }

    [Fact]
    public async Task A_package_is_installed_into_the_plugin_folder_under_its_key()
    {
        await _server.StartAsync(Ct);

        var response = await InstallAsync(
            Package(
                ("manifest.json", Manifest("sample", "Sample Plugin")),
                ("server/Sample.cs", "not C#")
            )
        );

        // Its source does not compile, so it is installed and its load fails, saying why.
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var plugin = (await JsonAsync(response)).GetProperty("plugin");
        plugin.GetProperty("key").GetString().Should().Be("sample");
        plugin.GetProperty("state").GetString().Should().Be("failed");
        File.Exists(Path.Combine(_folder, "sample", "manifest.json")).Should().BeTrue();
        File.Exists(Path.Combine(_folder, "sample", "server", "Sample.cs")).Should().BeTrue();
        Log().Should().Equal([("install sample 1.2.3", "failed")]);
    }

    [Fact]
    public async Task A_zipped_plugin_folder_is_installed_from_its_top_folder()
    {
        await _server.StartAsync(Ct);

        await InstallAsync(
            Package(
                ("bundle/manifest.json", Manifest("sample", "Sample Plugin")),
                ("bundle/server/Sample.cs", "not C#")
            )
        );

        File.Exists(Path.Combine(_folder, "sample", "server", "Sample.cs")).Should().BeTrue();
    }

    [Theory]
    [InlineData("""{ "Name": "No key", "Version": "1", "Author": "a" }""")]
    [InlineData("""{ "Name": "Bad", "Key": "../evil", "Version": "1", "Author": "a" }""")]
    [InlineData("""{ "Name": "No version", "Key": "sample", "Author": "a" }""")]
    [InlineData("not json")]
    public async Task A_package_with_a_bad_manifest_is_refused_and_changes_nothing(string manifest)
    {
        await _server.StartAsync(Ct);

        var response = await InstallAsync(
            Package(("manifest.json", manifest), ("server/Sample.cs", "not C#"))
        );

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var body = await JsonAsync(response);
        body.GetProperty("ok").GetBoolean().Should().BeFalse();
        body.GetProperty("message").GetString().Should().NotContain(Path.GetTempPath());
        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
        Log().Single().Outcome.Should().Be("failed");
    }

    [Fact]
    public async Task A_package_with_a_file_outside_its_folder_is_refused()
    {
        await _server.StartAsync(Ct);

        var response = await InstallAsync(
            Package(
                ("manifest.json", Manifest("sample", "Sample Plugin")),
                ("server/Sample.cs", "not C#"),
                ("../escaped.cs", "not C#")
            )
        );

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
        File.Exists(Path.Combine(Path.GetTempPath(), "escaped.cs")).Should().BeFalse();
    }

    /// <summary>
    /// The server compiles a plugin from its sources and runs nothing else, so a package with an
    /// executable file is not installed (a renamed one is found by its first bytes).
    /// </summary>
    [Theory]
    [InlineData("Sample.dll", "server/Sample.dll is a .dll file")]
    [InlineData("logo.png", "server/logo.png is a Linux executable or library (ELF)")]
    public async Task A_package_with_an_executable_file_is_refused_and_changes_nothing(
        string file,
        string reason
    )
    {
        await _server.StartAsync(Ct);

        var response = await InstallAsync(
            Package(
                ("manifest.json", Manifest("sample", "Sample")),
                ("server/Sample.cs", "public sealed class Sample { }"),
                ($"server/{file}", "\u007FELF")
            )
        );

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await JsonAsync(response)).GetProperty("message").GetString().Should().Contain(reason);
        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
    }

    [Fact]
    public async Task A_package_without_a_manifest_or_not_a_zip_is_refused()
    {
        await _server.StartAsync(Ct);

        (await InstallAsync(Package(("server/Sample.cs", "not C#"))))
            .StatusCode.Should()
            .Be(HttpStatusCode.UnprocessableEntity);
        (await InstallAsync(Encoding.UTF8.GetBytes("not a zip")))
            .StatusCode.Should()
            .Be(HttpStatusCode.UnprocessableEntity);
        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
    }

    [Fact]
    public async Task Installing_a_package_with_code_needs_the_install_node_by_name_besides_manage()
    {
        _holds = node => node != PermissionNodes.Admin.PLUGINS_INSTALL;
        await _server.StartAsync(Ct);

        (await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/plugins")))
            .GetProperty("canInstall")
            .GetBoolean()
            .Should()
            .BeFalse();
        var response = await InstallAsync(
            Package(("manifest.json", Manifest("sample", "Sample")), ("server/Sample.cs", "not C#"))
        );

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await JsonAsync(response))
            .GetProperty("message")
            .GetString()
            .Should()
            .Be(
                "Sample has code (server/Sample.cs): installing it needs admin.plugins.install. A data plugin (no C# sources; JSON, text, images and fonts only) needs only admin.plugins.manage."
            );
        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
        Log().Should().Equal([("install sample 1.2.3", "refused")]);
    }

    /// <summary>
    /// Content goes into the hotel's own tables (docs/packs.md), so a package that brings a
    /// section needs the node the panel's page for that data needs, besides the one for plugins.
    /// </summary>
    [Fact]
    public async Task A_package_with_content_needs_its_sections_node_and_a_plan_installs_nothing()
    {
        _holds = node =>
            node is not (PermissionNodes.Admin.PLUGINS_INSTALL or NotesContentSection.INSTALL_NODE);
        await _server.StartAsync(Ct);

        var package = Package(
            ("manifest.json", Manifest("sample", "Sample")),
            ("content/notes.json", """[{ "name": "a", "text": "one" }]""")
        );

        // The plan is refused as the install is, and a refused plan is on record too.
        foreach (var plan in new[] { true, false })
        {
            var refused = await InstallAsync(package, plan);

            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await JsonAsync(refused))
                .GetProperty("message")
                .GetString()
                .Should()
                .Be(
                    $"Sample brings notes (its content folder): installing it needs {NotesContentSection.INSTALL_NODE} too."
                );
        }

        var section = (
            await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/plugins/content-sections"))
        )
            .EnumerateArray()
            .Single();

        (
            section.GetProperty("name").GetString(),
            section.GetProperty("canInstall").GetBoolean(),
            section.GetProperty("canExport").GetBoolean(),
            section.GetProperty("listed").GetBoolean()
        )
            .Should()
            .Be(("notes", false, true, true));

        _holds = node => node != PermissionNodes.Admin.PLUGINS_INSTALL;

        var planned = await InstallAsync(package, plan: true);

        planned.StatusCode.Should().Be(HttpStatusCode.OK);
        Outcome(await JsonAsync(planned)).Should().Be(("a", "given"));
        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
        _notes.Rows.Should().BeEmpty();

        var installed = await InstallAsync(package);
        var body = await JsonAsync(installed);

        installed.StatusCode.Should().Be(HttpStatusCode.OK);
        Outcome(body).Should().Be(("a", "given"));
        body.GetProperty("content").GetProperty("summary").GetString().Should().Be("1 added");
        _notes.TextOf("a").Should().Be("one");

        // A plan that went through changed nothing, so it is not on record.
        Log()
            .Should()
            .Equal([
                ("install plan sample 1.2.3", "refused"),
                ("install sample 1.2.3", "refused"),
                ("install sample 1.2.3", "completed"),
            ]);
    }

    [Fact]
    public async Task How_a_plugins_rooms_are_built_is_said_with_the_install_and_whose_they_are_is_kept()
    {
        await _server.StartAsync(Ct);

        var installed = await InstallAsync(
            Package(
                ("manifest.json", Manifest("sample", "Sample")),
                ("content/notes.json", """[{ "name": "a", "text": "one" }]""")
            ),
            fields: [("roomOwner", "Alice"), ("roomsWithoutMissingFurni", "true")]
        );

        (await JsonAsync(installed))
            .GetProperty("content")
            .GetProperty("roomOwner")
            .GetString()
            .Should()
            .Be("Alice");
        _notes
            .Asked.Should()
            .BeEquivalentTo(new { RoomOwner = "Alice", RoomsWithoutMissingFurni = true });

        // Said of one install only; whose the rooms are is asked once.
        const string CONTENT = "/api/admin/plugins/sample/content";
        var again = await SendJsonAsync(HttpMethod.Post, CONTENT, new { });

        (await JsonAsync(again))
            .GetProperty("content")
            .GetProperty("roomOwner")
            .GetString()
            .Should()
            .Be("Alice");
        _notes
            .Asked.Should()
            .BeEquivalentTo(new { RoomOwner = "Alice", RoomsWithoutMissingFurni = false });

        await SendJsonAsync(
            HttpMethod.Post,
            CONTENT,
            new
            {
                roomOwner = "Bob",
                roomsWithoutMissingFurni = true,
                dryRun = true,
            }
        );

        _notes
            .Asked.Should()
            .BeEquivalentTo(new { RoomOwner = "Bob", RoomsWithoutMissingFurni = true });
        (await LedgerAsync())
            .GetProperty("roomOwner")
            .GetString()
            .Should()
            .Be("Alice", "a plan changes nothing");

        // An empty name is the hotel's owner again.
        await SendJsonAsync(HttpMethod.Post, CONTENT, new { roomOwner = "" });

        (await LedgerAsync()).GetProperty("roomOwner").ValueKind.Should().Be(JsonValueKind.Null);

        async Task<JsonElement> LedgerAsync() =>
            (await JsonAsync(await SendAsync(HttpMethod.Get, CONTENT))).GetProperty("ledger");
    }

    [Fact]
    public async Task An_installed_plugins_content_is_shown_and_installed_again_with_its_sections_node()
    {
        await _server.StartAsync(Ct);
        await InstallAsync(
            Package(
                ("manifest.json", Manifest("sample", "Sample")),
                ("content/notes.json", """[{ "name": "a", "text": "one" }]""")
            )
        );
        _notes.Put("a", "staff's");

        var status = await JsonAsync(
            await SendAsync(HttpMethod.Get, "/api/admin/plugins/sample/content")
        );

        status.GetProperty("brings")[0].GetString().Should().Be("notes");
        (
            status.GetProperty("version").GetString(),
            status.GetProperty("ledger").GetProperty("version").GetString()
        )
            .Should()
            .Be(("1.2.3", "1.2.3"));

        const string CONTENT = "/api/admin/plugins/sample/content";
        var planned = await SendJsonAsync(HttpMethod.Post, CONTENT, new { dryRun = true });

        Outcome(await JsonAsync(planned)).Should().Be(("a", "kept"));

        var forced = await SendJsonAsync(HttpMethod.Post, CONTENT, new { overwrite = true });

        Outcome(await JsonAsync(forced)).Should().Be(("a", "updated"));
        _notes.TextOf("a").Should().Be("one");

        _holds = node =>
            node is not (PermissionNodes.Admin.PLUGINS_INSTALL or NotesContentSection.INSTALL_NODE);

        (await SendJsonAsync(HttpMethod.Post, CONTENT, new { }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, "/api/admin/plugins/nope/content"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);
        Log()
            .Should()
            .Equal([
                ("install sample 1.2.3", "completed"),
                ("content install sample", "completed"),
                ("content install sample", "refused"),
            ]);
    }

    [Fact]
    public async Task The_hotels_rows_are_listed_and_packaged_only_with_the_sections_export_node()
    {
        const string KEYS = "/api/admin/plugins/content-sections/notes";
        const string PACKAGE = "/api/admin/plugins/hotel/package";

        PluginExportRequest? asked = null;
        var port = TestPorts.Free();
        var body = new
        {
            key = "mine",
            name = "Mine",
            version = "1.0.0",
            content = new[] { new { section = "notes", keys = new[] { "a" } } },
        };

        _notes.Put("a", "one");
        _fakes.Handlers["ExportAsync"] = call =>
        {
            asked = (PluginExportRequest)call.Args[1]!;
            return Task.FromResult<byte[]?>([1, 2, 3]);
        };

        var (server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{port}",
            _fakes,
            NullLoggerFactory.Instance,
            configure: services => services.AddSingleton(_fakes.Create<IHotelDataPlugin>())
        );

        await server.StartAsync(Ct);

        try
        {
            async Task<HttpResponseMessage> AskAsync(HttpMethod method, string path)
            {
                var request = new HttpRequestMessage(method, $"http://127.0.0.1:{port}{path}");

                request.Headers.Authorization = new("Bearer", "a-session");

                if (method == HttpMethod.Post)
                    request.Content = new StringContent(
                        JsonSerializer.Serialize(body),
                        Encoding.UTF8,
                        "application/json"
                    );

                return await _client.SendAsync(request, Ct);
            }

            (await JsonAsync(await AskAsync(HttpMethod.Get, KEYS)))
                .GetProperty("keys")[0]
                .GetString()
                .Should()
                .Be("a");
            (await AskAsync(HttpMethod.Post, PACKAGE)).StatusCode.Should().Be(HttpStatusCode.OK);
            asked!.Content!.Value.Single().Should().BeEquivalentTo(new { Section = "notes" });
            asked.Content.Value.Single().Keys!.Value.Should().Equal("a");

            _holds = node => node != NotesContentSection.EXPORT_NODE;
            asked = null;

            (await AskAsync(HttpMethod.Get, KEYS)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            var refused = await AskAsync(HttpMethod.Post, PACKAGE);

            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await JsonAsync(refused))
                .GetProperty("message")
                .GetString()
                .Should()
                .Be($"Packaging the hotel's notes needs {NotesContentSection.EXPORT_NODE}.");
            asked.Should().BeNull();
            (await AskAsync(HttpMethod.Get, "/api/admin/plugins/content-sections/stickers"))
                .StatusCode.Should()
                .Be(HttpStatusCode.NotFound);
            Log()
                .Should()
                .Equal([
                    ("package hotel as mine 1.0.0", "completed"),
                    ("package hotel as mine 1.0.0", "refused"),
                ]);
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>The one item of the one section of an answer's content report, and what became of it.</summary>
    private static (string? Key, string? Outcome) Outcome(JsonElement answer)
    {
        var item = answer.GetProperty("content").GetProperty("sections")[0].GetProperty("items")[0];

        return (item.GetProperty("key").GetString(), item.GetProperty("outcome").GetString());
    }

    /// <summary>
    /// A data plugin runs no code on either side (docs/plugin-data.md), so the node that guards
    /// server code does not guard it: staff who manage plugins install one. Anything that would
    /// put code in place, or take a plugin's code away, still needs admin.plugins.install.
    /// </summary>
    [Theory]
    [InlineData("data", null)]
    [InlineData("font", null)]
    [InlineData("page", "has code (wwwroot/src/page.html)")]
    [InlineData("script", "has code (wwwroot/src/mytheme.js)")]
    [InlineData(
        "texts",
        "brings texts or variables (its gamedata folder): installing it needs gamedata.manage too."
    )]
    [InlineData("replaces-code", "would replace the installed plugin sample, which has code")]
    public async Task A_data_plugin_installs_with_manage_alone(string kind, string? refusal)
    {
        _holds = node =>
            node != PermissionNodes.Admin.PLUGINS_INSTALL
            && node != PermissionNodes.Gamedata.MANAGE;
        await _server.StartAsync(Ct);

        if (kind == "replaces-code")
            WritePlugin("sample", "Sample");

        var key = kind == "replaces-code" ? "sample" : "mytheme";
        var files = new List<(string, string)>
        {
            ("manifest.json", DataManifest(key)),
            (
                "theme.json",
                """{ "styles": { "frame.header": { "type": "color", "default": "#6b6861" } } }"""
            ),
            ("wwwroot/template-patches.json", "[]"),
            ("wwwroot/src/frame.png", "PNG"),
            ("LICENSE", "MIT"),
        };

        if (kind == "font")
            files.Add(("wwwroot/src/styles/pixel.woff2", "wOF2"));
        if (kind == "page")
            files.Add(("wwwroot/src/page.html", "<script>alert(1)</script>"));
        if (kind == "script")
            files.Add(("wwwroot/src/mytheme.js", "export default {}"));
        if (kind == "texts")
            files.Add(("gamedata/external_texts.txt", "earnings.title=Riches"));

        var response = await InstallAsync(Package([.. files]));
        var message = (await JsonAsync(response)).GetProperty("message").GetString();

        if (refusal is null)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, message);
            File.Exists(Path.Combine(_folder, key, "wwwroot", "src", "frame.png"))
                .Should()
                .BeTrue();
            Log().Should().Equal([($"install {key} 1.0.0", "completed")]);
        }
        else
        {
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            message.Should().Contain(refusal);
            File.Exists(Path.Combine(_folder, key, "theme.json")).Should().BeFalse();
            Log().Should().Equal([($"install {key} 1.0.0", "refused")]);
        }
    }

    [Fact]
    public async Task A_rescan_with_a_plugin_that_fails_went_through_and_names_the_plugin_and_why()
    {
        // The command log read "did not go through" for every scan while one plugin failed to
        // load, though the scan itself ran (admin panel audit 2026-10-26).
        WritePlugin("broken", "Broken");
        await _server.StartAsync(Ct);

        var response = await SendAsync(HttpMethod.Post, "/api/admin/plugins/rescan");
        var body = await JsonAsync(response);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.GetProperty("ok").GetBoolean().Should().BeTrue();
        body.GetProperty("message")
            .GetString()
            .Should()
            .StartWith(
                "Scanned the plugin folders: no plugin loaded or taken away (0 loaded, 1 failed). broken failed: "
            );
        Log().Should().Equal([("rescan", "completed")]);
    }

    [Fact]
    public async Task Installing_is_refused_while_the_server_does_not_allow_uploads()
    {
        _uploadEnabled = false;
        _plugins = Restart();
        await _server.StartAsync(Ct);

        var list = await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/plugins"));
        list.GetProperty("uploadEnabled").GetBoolean().Should().BeFalse();

        var response = await InstallAsync(
            Package(("manifest.json", Manifest("sample", "Sample")), ("server/Sample.cs", "not C#"))
        );

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await JsonAsync(response))
            .GetProperty("message")
            .GetString()
            .Should()
            .Contain("UploadEnabled");
        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
    }

    [Fact]
    public async Task Uninstalling_needs_the_uninstall_node_and_the_key_typed_again()
    {
        WritePlugin("sample", "Sample Plugin");
        await _plugins.RescanAsync(Ct);
        _holds = node => node != PermissionNodes.Admin.PLUGINS_UNINSTALL;
        await _server.StartAsync(Ct);

        (await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/plugins")))
            .GetProperty("canUninstall")
            .GetBoolean()
            .Should()
            .BeFalse();
        (await SendAsync(HttpMethod.Get, "/api/admin/plugins/sample/uninstall"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        (
            await SendJsonAsync(
                HttpMethod.Post,
                "/api/admin/plugins/sample/uninstall",
                new { mode = "keep-data", confirm = "sample" }
            )
        )
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);

        _holds = _ => true;

        var plan = await JsonAsync(
            await SendAsync(HttpMethod.Get, "/api/admin/plugins/sample/uninstall")
        );

        plan.GetProperty("files")
            .EnumerateArray()
            .Select(x => x.GetString())
            .Should()
            .Equal("sample/");
        plan.GetProperty("refusal").ValueKind.Should().Be(JsonValueKind.Null);
        (
            await SendJsonAsync(
                HttpMethod.Post,
                "/api/admin/plugins/sample/uninstall",
                new { mode = "keep-data", confirm = "Sample" }
            )
        )
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
        Directory.Exists(Path.Combine(_folder, "sample")).Should().BeTrue();

        var response = await SendJsonAsync(
            HttpMethod.Post,
            "/api/admin/plugins/sample/uninstall",
            new { mode = "keep-data", confirm = "sample" }
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Directory.Exists(Path.Combine(_folder, "sample")).Should().BeFalse();
        Log()
            .Should()
            .Equal([
                ("uninstall plan sample", "refused"),
                ("uninstall sample keep-data", "refused"),
                ("uninstall sample keep-data", "completed"),
            ]);
    }

    [Fact]
    public async Task Linking_a_repository_needs_the_install_node_and_the_refusal_is_logged()
    {
        _holds = node => node != PermissionNodes.Admin.PLUGINS_INSTALL;
        await _server.StartAsync(Ct);

        var response = await SendJsonAsync(
            HttpMethod.Post,
            "/api/admin/plugins/sources",
            new { repository = "Diddyy/turbo-bugreport-plugin", follow = "latest" }
        );

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        Log().Should().Equal([("source add Diddyy/turbo-bugreport-plugin", "refused")]);
        _sources.List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_linked_repository_is_listed_with_whether_it_has_a_token_never_the_token()
    {
        await _server.StartAsync(Ct);

        var response = await SendJsonAsync(
            HttpMethod.Post,
            "/api/admin/plugins/sources",
            new
            {
                repository = "https://github.com/Diddyy/turbo-bugreport-plugin",
                follow = "latest",
                token = "ghp_secret",
            }
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        // The install it starts asks GitHub, which is not here: it ends at once.
        while (_sources.Job?.Status == PluginJobStatus.Running)
            await Task.Delay(20, Ct);

        var body = await (
            await SendAsync(HttpMethod.Get, "/api/admin/plugins")
        ).Content.ReadAsStringAsync(Ct);
        var source = JsonDocument
            .Parse(body)
            .RootElement.GetProperty("sources")
            .EnumerateArray()
            .Single();

        body.Should().NotContain("ghp_secret");
        source.GetProperty("repository").GetString().Should().Be("Diddyy/turbo-bugreport-plugin");
        source.GetProperty("hasToken").GetBoolean().Should().BeTrue();
        Log().Should().Equal([("source add Diddyy/turbo-bugreport-plugin", "completed")]);
    }

    [Fact]
    public void The_install_node_is_never_granted_by_a_wildcard()
    {
        new CorePermissionNodeSource()
            .Nodes.Single(n => n.Node == PermissionNodes.Admin.PLUGINS_INSTALL)
            .ExplicitOnly.Should()
            .BeTrue();
    }

    private PluginAdministration Restart()
    {
        var options = Options.Create(
            new PluginConfig { PluginFolderPath = _folder, UploadEnabled = _uploadEnabled }
        );
        var host = new ServiceCollection()
            .AddSingleton<IContentSection>(_notes)
            .BuildServiceProvider();
        var manager = new PluginManager(
            host,
            new AssemblyProcessor([]),
            options,
            NullLogger<PluginManager>.Instance
        );

        var tables = new PluginTables(
            _db,
            TestDatabaseDump.Create(),
            NullLogger<PluginTables>.Instance
        );
        var ledger = new PluginContentLedger(_db);
        var content = new PluginContent(host, ledger, NullLogger<PluginContent>.Instance);
        var plugins = new PluginAdministration(
            manager,
            tables,
            [
                tables,
                new PluginContentData(content, ledger, NullLogger<PluginContentData>.Instance),
            ],
            NullLogger<PluginAdministration>.Instance,
            content
        );

        // GitHub is not asked here (PluginSourcesTests asks a stand-in): every request fails.
        _sources = new PluginSources(
            manager,
            plugins,
            new PluginJobs(
                new Fakes().Create<IHostApplicationLifetime>(),
                TimeProvider.System,
                NullLogger<PluginJobs>.Instance
            ),
            new PluginSecrets(options, NullLogger<PluginSecrets>.Instance),
            new GitHubClient(new HttpClient(new NoGitHub()), options.Value.GitHubApiUrl),
            options,
            TimeProvider.System,
            NullLogger<PluginSources>.Instance
        );

        return plugins;
    }

    private sealed class NoGitHub : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private void WritePlugin(string key, string name)
    {
        var dir = Path.Combine(_folder, key);

        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "manifest.json"), Manifest(key, name));
        PluginBuilder.WriteSources(dir, ["not C#"]);
    }

    private static string DataManifest(string key) =>
        JsonSerializer.Serialize(
            new
            {
                Name = "My theme",
                Key = key,
                Version = "1.0.0",
                Author = "Staff",
            }
        );

    private static string Manifest(string key, string name) =>
        JsonSerializer.Serialize(
            new
            {
                Name = name,
                Key = key,
                Version = "1.2.3",
                Author = "Staff",
            }
        );

    private static byte[] Package(params (string Name, string Content)[] files)
    {
        using var memory = new MemoryStream();

        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, content) in files)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(content));
            }

        return memory.ToArray();
    }

    private (string Arguments, string Outcome)[] Log()
    {
        using var db = _db.CreateDbContext();

        db.CommandLogs.Should().OnlyContain(x => x.Command == "plugin" && x.Source == "panel");

        return
        [
            .. db.CommandLogs.OrderBy(x => x.Id).ToList().Select(x => (x.Arguments, x.Outcome)),
        ];
    }

    private async Task<HttpResponseMessage> InstallAsync(
        byte[] package,
        bool plan = false,
        params (string Name, string Value)[] fields
    )
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(package);

        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        form.Add(file, "file", "plugin.zip");

        foreach (var (name, value) in fields)
            form.Add(new StringContent(value), name);

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"http://127.0.0.1:{_port}/api/admin/plugins/install{(plan ? "/plan" : "")}"
        )
        {
            Content = form,
        };

        request.Headers.Authorization = new("Bearer", "a-session");

        return await _client.SendAsync(request, Ct);
    }

    private async Task<HttpResponseMessage> SendJsonAsync(
        HttpMethod method,
        string path,
        object body
    )
    {
        var request = new HttpRequestMessage(method, $"http://127.0.0.1:{_port}{path}")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(body),
                Encoding.UTF8,
                "application/json"
            ),
        };

        request.Headers.Authorization = new("Bearer", "a-session");

        return await _client.SendAsync(request, Ct);
    }

    [Fact]
    public async Task A_plugins_patches_say_where_clients_load_its_files()
    {
        // The panel's preview reads a draft's relative pictures there: the file clients load is under patches/.
        var port = TestPorts.Free();
        var registry = new ClientModuleRegistry(
            new TestOptionsMonitor<GamedataConfig>(
                new GamedataConfig { PublicUrl = "https://gamedata.example.com/" }
            ),
            NullLogger<ClientModuleRegistry>.Instance
        );

        _fakes.Handlers["PatchesAsync"] = _ => Task.FromResult(ImmutableArray<HotelPatch>.Empty);

        var (server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{port}",
            _fakes,
            NullLoggerFactory.Instance,
            configure: services =>
                services
                    .AddSingleton(_fakes.Create<IHotelDataPlugin>())
                    .AddSingleton<IClientModuleDirectory>(registry)
        );

        await server.StartAsync(Ct);

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"http://127.0.0.1:{port}/api/admin/plugins/night/patches"
            );

            request.Headers.Authorization = new("Bearer", "a-session");

            using var response = await _client.SendAsync(request, Ct);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            (await JsonAsync(response))
                .GetProperty("base")
                .GetString()
                .Should()
                .Be("https://gamedata.example.com/gamedata/plugins/night/");
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, $"http://127.0.0.1:{_port}{path}");

        request.Headers.Authorization = new("Bearer", "a-session");

        return await _client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
}
