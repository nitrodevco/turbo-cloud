using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Players.Permissions;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Tests.Support.NotesContentSection;

namespace Turbo.Tests.Admin;

/// <summary>
/// The panel's routes over the hotel's content packs (<c>docs/packs.md</c>), over the real
/// installer: what installing, planning and making one needs, what staff are shown of it, and
/// what goes on record.
/// </summary>
public sealed class PackEndpointsTests : IAsyncDisposable
{
    private const string PACKS = "/api/admin/packs";

    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly HttpClient _client = new();
    private readonly NotesContentSection _notes = new();
    private readonly PackHarness _packs;
    private readonly IHostedService _server;
    private readonly string _url = $"http://127.0.0.1:{TestPorts.Free()}";

    /// <summary>The nodes the staff member holds.</summary>
    private Func<string, bool> _holds = _ => true;

    public PackEndpointsTests()
    {
        _packs = new PackHarness(_db, _notes);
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
        (_server, _, _) = AdminApiServerTests.Build(
            _url,
            _fakes,
            NullLoggerFactory.Instance,
            configure: services => services.AddSingleton(_packs.Packs)
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.StopAsync(CancellationToken.None);
        _packs.Dispose();
        _db.Dispose();
    }

    /// <summary>
    /// A pack writes into the hotel's own tables, so what it needs is the node the panel's own
    /// page for that data needs.
    /// </summary>
    [Fact]
    public async Task Installing_a_pack_needs_the_node_of_each_section_and_a_plan_changes_nothing()
    {
        await _server.StartAsync(Ct);

        var package = Pack("1.0.0", ("a", "one"));

        // Without the node of any section the upload is not even read.
        _holds = node => node != INSTALL_NODE;

        foreach (var verb in new[] { "plan", "install" })
        {
            var refused = await UploadAsync(verb, package);

            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await MessageAsync(refused)).Should().Be("You can't install content packs.");
        }

        (await JsonAsync(await GetAsync("")))
            .GetProperty("canInstall")
            .GetBoolean()
            .Should()
            .BeFalse();

        var section = (await JsonAsync(await GetAsync("/sections"))).EnumerateArray().Single();

        (
            section.GetProperty("name").GetString(),
            section.GetProperty("canInstall").GetBoolean(),
            section.GetProperty("canExport").GetBoolean(),
            section.GetProperty("listed").GetBoolean()
        )
            .Should()
            .Be(("notes", false, true, true));

        _holds = _ => true;

        var planned = await JsonAsync(await UploadAsync("plan", package));

        Item(planned).Should().Be(("a", "given", null));
        _notes.Rows.Should().BeEmpty();
        (await JsonAsync(await GetAsync(""))).GetProperty("packs").GetArrayLength().Should().Be(0);

        var installed = await JsonAsync(await UploadAsync("install", package));

        Item(installed).Should().Be(("a", "given", null));
        installed.GetProperty("report").GetProperty("summary").GetString().Should().Be("1 added");
        _notes.TextOf("a").Should().Be("one");

        // A plan that went through changed nothing, so it is not on record.
        Log()
            .Should()
            .Equal(
                ("plan", "refused"),
                ("install", "refused"),
                ("install pack 1.0.0", "completed")
            );
    }

    [Fact]
    public async Task A_pack_of_a_section_the_staff_member_may_not_change_is_refused_by_name()
    {
        using var db = new SqliteDb();
        using var packs = new PackHarness(db, _notes, new OtherNode());
        var url = $"http://127.0.0.1:{TestPorts.Free()}";
        var (server, _, _) = AdminApiServerTests.Build(
            url,
            _fakes,
            NullLoggerFactory.Instance,
            configure: services => services.AddSingleton(packs.Packs)
        );

        await server.StartAsync(Ct);

        try
        {
            _holds = node => node != OtherNode.NODE;

            var refused = await UploadAsync(
                "install",
                PackHarness.Zip(
                    PackHarness.KEY,
                    "1.0.0",
                    ("content/notes.json", """[{ "name": "a", "text": "one" }]"""),
                    ("content/other.json", "[]")
                ),
                url: url
            );

            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await MessageAsync(refused))
                .Should()
                .Be($"pack brings others: installing it needs {OtherNode.NODE}.");
            _notes.Rows.Should().BeEmpty();
            Log().Should().Equal(("install pack 1.0.0", "refused"));
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_plan_shows_what_staff_changed_beside_the_packs_and_the_install_does_as_they_choose()
    {
        await _server.StartAsync(Ct);
        await UploadAsync("install", Pack("1.0.0", ("a", "one")));
        _notes.Put("a", "staff's");

        var update = Pack("1.1.0", ("a", "two"));
        var planned = await JsonAsync(await UploadAsync("plan", update));
        var item = Items(planned).Single();

        Item(planned).Should().Be(("a", "updated", "staff-changed"));
        (planned.GetProperty("replaces").GetString(), planned.GetProperty("version").GetString())
            .Should()
            .Be(("1.0.0", "1.1.0"));
        item.GetProperty("hotelValue").GetString().Should().Be("""{"name":"a","text":"staff's"}""");
        item.GetProperty("packValue").GetString().Should().Be("""{"name":"a","text":"two"}""");

        var kept = await JsonAsync(
            await UploadAsync(
                "install",
                update,
                new { choices = new { notes = new { a = false } } }
            )
        );

        Item(kept).Should().Be(("a", "kept", "staff-changed"));
        _notes.TextOf("a").Should().Be("staff's");

        // Installed again from the files the server keeps, with nothing chosen: the pack's.
        var again = await PostAsync("/installed/pack/plan", new { });

        Item(await JsonAsync(again)).Should().Be(("a", "updated", "staff-changed"));
        _notes.TextOf("a").Should().Be("staff's");
        Item(await JsonAsync(await PostAsync("/installed/pack/install", new { })))
            .Should()
            .Be(("a", "updated", "staff-changed"));
        _notes.TextOf("a").Should().Be("two");

        var pack = (await JsonAsync(await GetAsync("")))
            .GetProperty("packs")
            .EnumerateArray()
            .Single();

        (
            pack.GetProperty("key").GetString(),
            pack.GetProperty("version").GetString(),
            pack.GetProperty("installedVersion").GetString(),
            pack.GetProperty("held").GetInt32(),
            pack.GetProperty("hasFiles").GetBoolean()
        )
            .Should()
            .Be(("pack", "1.1.0", "1.1.0", 1, true));
        (await JsonAsync(await GetAsync("/installed/pack")))
            .GetProperty("ledger")
            .GetProperty("sections")[0]
            .GetProperty("items")[0]
            .GetProperty("key")
            .GetString()
            .Should()
            .Be("a");

        _holds = node => node != INSTALL_NODE;
        (await PostAsync("/installed/pack/install", new { }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        _holds = _ => true;

        foreach (
            var unknown in new[]
            {
                await GetAsync("/installed/nope"),
                await PostAsync("/installed/nope/install", new { }),
            }
        )
            unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);

        Log()
            .Should()
            .Equal(
                ("install pack 1.0.0", "completed"),
                ("install pack 1.1.0", "completed"),
                ("install pack 1.1.0", "completed"),
                ("install pack 1.1.0", "refused")
            );
    }

    [Fact]
    public async Task How_a_packs_rooms_are_built_is_said_with_the_install_and_whose_they_are_is_kept()
    {
        await _server.StartAsync(Ct);

        var installed = await JsonAsync(
            await UploadAsync(
                "install",
                Pack("1.0.0", ("a", "one")),
                new { roomOwner = "Alice", roomsWithoutMissingFurni = true }
            )
        );

        Owner(installed.GetProperty("report")).Should().Be("Alice");
        _notes
            .Asked.Should()
            .BeEquivalentTo(new { RoomOwner = "Alice", RoomsWithoutMissingFurni = true });

        // Said of one install only; whose the rooms are is asked once.
        Owner(
                (await JsonAsync(await PostAsync("/installed/pack/install", new { }))).GetProperty(
                    "report"
                )
            )
            .Should()
            .Be("Alice");
        _notes
            .Asked.Should()
            .BeEquivalentTo(new { RoomOwner = "Alice", RoomsWithoutMissingFurni = false });

        await PostAsync("/installed/pack/plan", new { roomOwner = "Bob" });
        (await LedgerOwnerAsync()).Should().Be("Alice", "a plan changes nothing");

        // An empty name is the hotel's owner again.
        await PostAsync("/installed/pack/install", new { roomOwner = "" });
        (await LedgerOwnerAsync()).Should().BeNull();

        async Task<string?> LedgerOwnerAsync() =>
            Owner((await JsonAsync(await GetAsync("/installed/pack"))).GetProperty("ledger"));

        static string? Owner(JsonElement report) => report.GetProperty("roomOwner").GetString();
    }

    [Fact]
    public async Task The_hotels_rows_are_listed_and_made_a_pack_of_only_with_the_sections_export_node()
    {
        await _server.StartAsync(Ct);
        _notes.Put("a", "one");
        _notes.Put("b", "one");

        var body = new
        {
            key = "mine",
            name = "Mine",
            version = "1.0.0",
            content = new[] { new { section = "notes", keys = new[] { "a" } } },
        };

        (await JsonAsync(await GetAsync("/sections/notes")))
            .GetProperty("rows")
            .EnumerateArray()
            .Select(x => (x.GetProperty("key").GetString(), x.GetProperty("name").GetString()))
            .Should()
            .Equal(("a", "one"), ("b", "one"));

        var made = await PostAsync("/make", body);

        made.StatusCode.Should().Be(HttpStatusCode.OK);
        made.Content.Headers.ContentDisposition!.FileName.Should().Be("mine-1.0.0.zip");

        using var other = new SqliteDb();
        var notes = new NotesContentSection();
        using var packs = new PackHarness(other, notes);

        await packs.InstallAsync(await made.Content.ReadAsByteArrayAsync(Ct));
        notes.Rows.Values.Select(x => x.Name).Should().Equal("a");

        _holds = node => node != EXPORT_NODE;
        (await GetAsync("/sections/notes")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var refused = await PostAsync("/make", body);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(refused))
            .Should()
            .Be($"Packing the hotel's notes needs {EXPORT_NODE}.");
        _holds = _ => true;

        (await GetAsync("/sections/stickers")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var bad = await PostAsync(
            "/make",
            new
            {
                key = "../up",
                name = "Up",
                version = "1",
            }
        );

        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Log().Should().Equal(("make mine 1.0.0", "completed"), ("make mine 1.0.0", "refused"));
    }

    /// <summary>
    /// A row brings what it uses out of the hotel too, so whoever makes the pack needs the node of
    /// that data as if they had chosen it.
    /// </summary>
    [Fact]
    public async Task A_plan_of_a_new_pack_shows_what_its_rows_bring_and_needs_the_node_of_that_too()
    {
        using var db = new SqliteDb();
        var notes = new NotesContentSection { NeedsOf = "other" };
        var others = new OtherNode();
        using var packs = new PackHarness(db, notes, others);
        var url = $"http://127.0.0.1:{TestPorts.Free()}";
        var (server, _, _) = AdminApiServerTests.Build(
            url,
            _fakes,
            NullLoggerFactory.Instance,
            configure: services => services.AddSingleton(packs.Packs)
        );
        var body = new
        {
            key = "mine",
            name = "Mine",
            version = "1.0.0",
            content = new[] { new { section = "notes", keys = new[] { "a", "b" } } },
        };

        notes.Put("a", "one", needs: "x");
        notes.Put("b", "two", needs: "habbo's");
        others.Put("x", "brought");
        others.Put("y", "left");

        await server.StartAsync(Ct);

        try
        {
            var draft = await JsonAsync(await PostAsync("/make/plan", body, url));

            draft
                .GetProperty("sections")
                .EnumerateArray()
                .SelectMany(x =>
                    x.GetProperty("rows")
                        .EnumerateArray()
                        .Select(row =>
                            (
                                x.GetProperty("name").GetString(),
                                row.GetProperty("key").GetString(),
                                row.GetProperty("name").GetString(),
                                row.GetProperty("for").GetString()
                            )
                        )
                )
                .Should()
                .Equal(
                    ("notes", "a", "one", null),
                    ("notes", "b", "two", null),
                    ("other", "x", "brought", "one")
                );
            draft
                .GetProperty("named")
                .EnumerateArray()
                .Select(x => x.GetString())
                .Should()
                .Equal("note habbo's");

            _holds = node => node != OtherNode.EXPORT;

            foreach (var route in new[] { "/make/plan", "/make" })
            {
                var refused = await PostAsync(route, body, url);

                refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
                (await MessageAsync(refused))
                    .Should()
                    .Be($"Packing the hotel's others needs {OtherNode.EXPORT}.");
            }

            // A plan that went through gave nothing away, so it is not on record.
            Log().Should().Equal(("make plan", "refused"), ("make mine 1.0.0", "refused"));
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_form_with_no_pack_in_it_is_refused_with_why_and_staff_who_may_not_see_content_see_none()
    {
        await _server.StartAsync(Ct);

        (await MessageAsync(await UploadAsync("install", null)))
            .Should()
            .Be("Choose a content pack.");

        var plugin = await UploadAsync(
            "install",
            PackHarness.ZipOf(("manifest.json", "{}"u8.ToArray()))
        );

        plugin.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(plugin))
            .Should()
            .Be("This is a plugin, not a content pack: install it on the Plugins page.");

        // Shorter than any zip, and one cut off in the middle of a file.
        foreach (
            var (upload, why) in new[]
            {
                ("not a zip"u8.ToArray(), "The package isn't a zip file."),
                (
                    Damaged(Pack("1.0.0", ("a", "one"))),
                    "The package is damaged: one of its files can't be unpacked."
                ),
            }
        )
        {
            var refused = await UploadAsync("install", upload);

            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await MessageAsync(refused)).Should().Be(why);
        }

        Log().Should().AllBeEquivalentTo(("install pack.zip", "failed"));

        _holds = node => node != PermissionNodes.Admin.CONTENT_VIEW;
        (await GetAsync("")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>A section whose data another node than the notes' changes.</summary>
    private sealed class OtherNode() : NotesContentSection("other", "Others", 2)
    {
        public const string NODE = PermissionNodes.Gamedata.MANAGE;
        public const string EXPORT = PermissionNodes.Catalog.MANAGE;

        public override string InstallNode => NODE;

        public override string ExportNode => EXPORT;
    }

    /// <summary>The package with the first file's data overwritten: its list of files is whole.</summary>
    private static byte[] Damaged(byte[] package)
    {
        var name = package.AsSpan().IndexOf("pack.json"u8) + "pack.json".Length;

        package.AsSpan(name, 12).Fill(0xFF);

        return package;
    }

    private static byte[] Pack(string version, params (string Name, string Text)[] notes) =>
        PackHarness.Zip(
            PackHarness.KEY,
            version,
            (
                "content/notes.json",
                JsonSerializer.Serialize(notes.Select(x => new { name = x.Name, text = x.Text }))
            )
        );

    private static IEnumerable<JsonElement> Items(JsonElement answer) =>
        answer
            .GetProperty("report")
            .GetProperty("sections")[0]
            .GetProperty("items")
            .EnumerateArray();

    /// <summary>The one item of an answer: what became of it, and what staff are to choose of it.</summary>
    private static (string? Key, string? Outcome, string? Conflict) Item(JsonElement answer)
    {
        var item = Items(answer).Single();

        return (
            item.GetProperty("key").GetString(),
            item.GetProperty("outcome").GetString(),
            item.GetProperty("conflict").GetString()
        );
    }

    private (string Arguments, string Outcome)[] Log()
    {
        using var db = _db.CreateDbContext();

        db.CommandLogs.Should().OnlyContain(x => x.Command == "pack" && x.Source == "panel");

        return
        [
            .. db.CommandLogs.OrderBy(x => x.Id).ToList().Select(x => (x.Arguments, x.Outcome)),
        ];
    }

    private Task<HttpResponseMessage> UploadAsync(
        string verb,
        byte[]? package,
        object? options = null,
        string? url = null
    )
    {
        var form = new MultipartFormDataContent();

        if (package is not null)
        {
            var file = new ByteArrayContent(package);

            file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            form.Add(file, "file", "pack.zip");
        }

        form.Add(
            new StringContent(options is null ? "" : JsonSerializer.Serialize(options)),
            "options"
        );

        return SendAsync(HttpMethod.Post, $"{url ?? _url}{PACKS}/{verb}", form);
    }

    private Task<HttpResponseMessage> GetAsync(string path) =>
        SendAsync(HttpMethod.Get, $"{_url}{PACKS}{path}");

    private Task<HttpResponseMessage> PostAsync(string path, object body, string? url = null) =>
        SendAsync(
            HttpMethod.Post,
            $"{url ?? _url}{PACKS}{path}",
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        );

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string url,
        HttpContent? content = null
    )
    {
        var request = new HttpRequestMessage(method, url) { Content = content };

        request.Headers.Authorization = new("Bearer", "a-session");

        return await _client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;

    private static async Task<string?> MessageAsync(HttpResponseMessage response) =>
        (await JsonAsync(response)).GetProperty("message").GetString();
}
