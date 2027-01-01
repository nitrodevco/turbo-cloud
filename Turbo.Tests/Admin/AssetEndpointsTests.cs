using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Assets.Nitro;
using Turbo.Database.Entities.Assets;
using Turbo.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players.Permissions;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The panel's Assets page (<c>/api/admin/assets</c>): staff who may see the gamedata list, open and
/// download bundles and read the checks, in the words the spec names; only those who may change it
/// upload, delete and sync. A Habbo check from the panel goes on to a sync.
/// </summary>
public sealed class AssetEndpointsTests : IAsyncDisposable
{
    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly AssetFolder _folder;
    private readonly HttpClient _client = new();
    private readonly int _port;
    private readonly IHostedService _server;

    /// <summary>The nodes the staff member holds.</summary>
    private Func<string, bool> _holds = _ => true;

    public AssetEndpointsTests()
    {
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

        _folder = new AssetFolder(_db);
        _fakes.Instances[(typeof(IAssetBundleService), null)] = new AssetBundleService(
            _db,
            Options.Create(_folder.Config),
            _folder.Store,
            new AssetBundleChecks(_db, Options.Create(_folder.Config), _folder.Store),
            _folder.FigureLibraries,
            _folder.EffectLibraries,
            _folder.PetLibraries,
            TimeProvider.System,
            NullLogger<IAssetBundleService>.Instance
        );
        _db.Insert(
            new AssetBundleEntity
            {
                Id = 1,
                Kind = AssetBundleKind.Furniture,
                Name = "broken",
                Revision = "3",
                Source = AssetBundleSource.Habbo,
                Error = "Habbo has no file at its address.",
                UpdatedAt = DateTime.UtcNow,
            }
        );

        _db.Insert(
            new AssetPublishTargetEntity
            {
                Id = 1,
                Name = "Live",
                Protocol = PublishProtocol.Folder,
                RemotePath = "/srv/assets",
            }
        );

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
        _folder.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task A_bundle_uploaded_is_listed_opened_downloaded_checked_and_deleted()
    {
        await _server.StartAsync(Ct);

        var uploaded = await SendAsync(
            HttpMethod.Post,
            "/api/admin/assets/bundles",
            Upload("lamp.swf", "furniture")
        );

        uploaded.StatusCode.Should().Be(HttpStatusCode.OK);
        var bundle = await JsonAsync(uploaded);
        bundle.GetProperty("kind").GetString().Should().Be("furniture");
        bundle.GetProperty("name").GetString().Should().Be("lamp");
        bundle.GetProperty("source").GetString().Should().Be("upload");
        bundle.GetProperty("revision").ValueKind.Should().Be(JsonValueKind.Null);
        bundle.GetProperty("ids").GetArrayLength().Should().Be(0);
        bundle.GetProperty("used").GetBoolean().Should().BeFalse();
        var hash = bundle.GetProperty("hash").GetString();

        var unused = await JsonAsync(
            await SendAsync(
                HttpMethod.Get,
                "/api/admin/assets/bundles?kind=furniture&status=unused"
            )
        );
        unused.GetProperty("total").GetInt32().Should().Be(2);
        unused.GetProperty("pageSize").GetInt32().Should().Be(60);
        unused
            .GetProperty("items")
            .EnumerateArray()
            .Select(x => x.GetProperty("name").GetString())
            .Should()
            .Equal("broken", "lamp");
        var failed = await JsonAsync(
            await SendAsync(HttpMethod.Get, "/api/admin/assets/bundles?status=failed")
        );
        failed.GetProperty("items")[0].GetProperty("error").GetString().Should().Contain("no file");

        var detail = await JsonAsync(
            await SendAsync(HttpMethod.Get, "/api/admin/assets/bundles/furniture/lamp")
        );
        detail.GetProperty("path").GetString().Should().Be("bundled/furniture/lamp.nitro");
        detail.GetProperty("hash").GetString().Should().Be(hash);
        detail
            .GetProperty("files")
            .EnumerateArray()
            .Select(x => x.GetProperty("name").GetString())
            .Should()
            .Contain("test_box.json");

        var file = await SendAsync(HttpMethod.Get, "/api/admin/assets/bundles/furniture/lamp/file");
        file.StatusCode.Should().Be(HttpStatusCode.OK);
        GamedataBytes.Hash(await file.Content.ReadAsByteArrayAsync(Ct)).Should().Be(hash);

        var checks = (await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/assets/checks")))
            .GetProperty("items")
            .EnumerateArray()
            .ToDictionary(x => x.GetProperty("id").GetString()!);
        checks["failed"].GetProperty("severity").GetString().Should().Be("warning");
        checks["failed"].GetProperty("status").GetString().Should().Be("failed");
        checks["failed"].GetProperty("kind").ValueKind.Should().Be(JsonValueKind.Null);
        checks["furniture-unused"].GetProperty("kind").GetString().Should().Be("furniture");
        checks["furniture-unused"].GetProperty("count").GetInt32().Should().Be(2);
        checks["furniture-missing"].GetProperty("severity").GetString().Should().Be("error");

        var overview = await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/assets"));
        overview.GetProperty("canManage").GetBoolean().Should().BeTrue();
        overview.GetProperty("targets").GetInt32().Should().Be(1);
        overview.GetProperty("job").ValueKind.Should().Be(JsonValueKind.Null);
        overview.GetProperty("checks").GetProperty("warnings").GetInt32().Should().Be(2);
        overview
            .GetProperty("kinds")
            .EnumerateArray()
            .Select(x => x.GetProperty("kind").GetString())
            .Should()
            .Equal(
                "furniture",
                "effect",
                "pet",
                "figure",
                "template",
                "room",
                "furni-icon",
                "catalog-icon",
                "badge",
                "catalog-image",
                "sound",
                "library-image"
            );

        (await SendAsync(HttpMethod.Delete, "/api/admin/assets/bundles/furniture/lamp"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NoContent);
        (await SendAsync(HttpMethod.Get, "/api/admin/assets/bundles/furniture/lamp"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, "/api/admin/assets/bundles/chairs/lamp"))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
        (await SendAsync(HttpMethod.Get, "/api/admin/assets/bundles?status=pretty"))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task An_uploaded_effect_is_listed_under_its_number_and_given_a_length_of_its_own()
    {
        await _server.StartAsync(Ct);

        // Found to be an effect by what the file holds.
        var uploaded = await SendAsync(
            HttpMethod.Post,
            "/api/admin/assets/upload",
            Any("MyGlow.nitro", EffectBundles.Effect("MyGlow", 500))
        );

        uploaded
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await uploaded.Content.ReadAsStringAsync(Ct));
        (await JsonAsync(uploaded))
            .GetProperty("bundle")
            .GetProperty("ids")
            .EnumerateArray()
            .Select(x => x.GetInt32())
            .Should()
            .Equal(500);

        async Task<JsonElement> LengthAsync() =>
            (
                await JsonAsync(
                    await SendAsync(HttpMethod.Get, "/api/admin/assets/bundles/effect/MyGlow")
                )
            ).GetProperty("effectDurationSeconds");

        Task<HttpResponseMessage> SetAsync(int effect, string seconds) =>
            SendAsync(
                HttpMethod.Put,
                $"/api/admin/assets/effects/{effect}/duration",
                new StringContent(
                    $$"""{"seconds":{{seconds}}}""",
                    Encoding.UTF8,
                    "application/json"
                )
            );

        (await LengthAsync()).ValueKind.Should().Be(JsonValueKind.Null);
        (await SetAsync(500, "90")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LengthAsync()).GetInt32().Should().Be(90);

        // The hotel's usual length again; an effect it has not; a length under a second.
        (await SetAsync(500, "null")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LengthAsync()).ValueKind.Should().Be(JsonValueKind.Null);
        (await SetAsync(501, "90")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SetAsync(500, "0")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Changing it is for staff who may change the gamedata.
        _holds = node => node != PermissionNodes.Gamedata.MANAGE;
        (await SetAsync(500, "90")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await LengthAsync()).ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task The_effects_icons_come_from_the_inventory_library()
    {
        await _server.StartAsync(Ct);

        var none = await JsonAsync(
            await SendAsync(HttpMethod.Get, "/api/admin/assets/effect-icons")
        );
        none.GetProperty("icons").EnumerateObject().Should().BeEmpty();

        byte[] icon = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];
        var bundle = NitroBundle
            .Create(
                new Dictionary<string, byte[]>
                {
                    ["habbo-inventory-com.json"] = Encoding.UTF8.GetBytes("{}"),
                    ["habbo-inventory-com-fx_icon_178.png"] = icon,
                    ["habbo-inventory-com-fx_icon_x.png"] = icon,
                    ["habbo-inventory-com-tab_effects.png"] = icon,
                }
            )
            .Write();

        await _folder.Store.WriteAsync(AssetBundleKind.Template, "habbo-inventory-com", bundle, Ct);
        _db.Insert(
            new AssetBundleEntity
            {
                Id = 2,
                Kind = AssetBundleKind.Template,
                Name = "habbo-inventory-com",
                Source = AssetBundleSource.Built,
                Hash = GamedataBytes.Hash(bundle),
                UpdatedAt = DateTime.UtcNow,
            }
        );

        var icons = (
            await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/assets/effect-icons"))
        )
            .GetProperty("icons")
            .EnumerateObject()
            .ToDictionary(x => x.Name, x => x.Value.GetString());

        icons
            .Should()
            .Equal(new Dictionary<string, string?> { ["178"] = Convert.ToBase64String(icon) });
    }

    [Fact]
    public async Task An_upload_it_can_not_take_says_why()
    {
        await _server.StartAsync(Ct);

        var response = await SendAsync(
            HttpMethod.Post,
            "/api/admin/assets/bundles",
            Upload("lamp.txt", "furniture")
        );

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain(".swf, .hab or .nitro");
        (
            await SendAsync(
                HttpMethod.Post,
                "/api/admin/assets/bundles",
                Upload("lamp.swf", "chairs")
            )
        )
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Only_staff_who_may_change_the_gamedata_upload_delete_and_sync()
    {
        await _server.StartAsync(Ct);
        _holds = node => node != PermissionNodes.Gamedata.MANAGE;

        (await SendAsync(HttpMethod.Get, "/api/admin/assets/bundles"))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
        (await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/assets")))
            .GetProperty("canManage")
            .GetBoolean()
            .Should()
            .BeFalse();
        (
            await SendAsync(
                HttpMethod.Post,
                "/api/admin/assets/bundles",
                Upload("lamp.swf", "furniture")
            )
        )
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Delete, "/api/admin/assets/bundles/furniture/broken"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Post, "/api/admin/assets/sync"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        _fakes.Log.Of("Start").Should().BeEmpty();

        _holds = node => node == PermissionNodes.Admin.PANEL;

        (await SendAsync(HttpMethod.Get, "/api/admin/assets/checks"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_sync_answers_its_job_and_a_second_while_one_runs_is_refused()
    {
        await _server.StartAsync(Ct);
        _fakes.Handlers["Start"] = _ => Job();

        var started = await JsonAsync(await SendAsync(HttpMethod.Post, "/api/admin/assets/sync"));

        started.GetProperty("kind").GetString().Should().Be("sync");
        started.GetProperty("status").GetString().Should().Be("running");
        started.GetProperty("log").GetArrayLength().Should().Be(0);

        _fakes.Handlers["Start"] = _ => throw new InvalidOperationException("A sync is running.");

        var refused = await SendAsync(HttpMethod.Post, "/api/admin/assets/sync");

        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await SendAsync(HttpMethod.Post, "/api/admin/assets/job/cancel"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict);
        (await SendAsync(HttpMethod.Get, "/api/admin/assets/job"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task The_gamedata_status_builds_no_file_and_the_files_are_asked_for_by_themselves()
    {
        _fakes.Handlers["GetCurrentAsync"] = call =>
            Task.FromResult(
                new GamedataFileContent(
                    new GamedataFileSnapshot
                    {
                        File = (string)call.Args[0]!,
                        Hash = "abc",
                        Size = 1,
                        BuiltAt = DateTime.UnixEpoch,
                    },
                    []
                )
            );
        _fakes.Handlers["get_PublicUrl"] = _ => "https://files.example.com";
        await _server.StartAsync(Ct);

        var status = await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/gamedata"));

        // The panel links each file's address from it.
        status.GetProperty("publicUrl").GetString().Should().Be("https://files.example.com");
        // Every gamedata page waits on it, and after a restart each file is built to be told of.
        _fakes.Log.Of("GetCurrentAsync").Should().BeEmpty();

        var files = await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/gamedata/files"));

        foreach (
            var (name, file) in new[]
            {
                ("furnitureData", GamedataFiles.FURNITURE_DATA),
                ("productData", GamedataFiles.PRODUCT_DATA),
                ("externalTexts", GamedataFiles.EXTERNAL_TEXTS),
                ("externalVariables", GamedataFiles.EXTERNAL_VARIABLES),
                ("figureData", GamedataFiles.FIGURE_DATA),
                ("figureMap", GamedataFiles.FIGURE_MAP),
                ("effectMap", GamedataFiles.EFFECT_MAP),
            }
        )
            files.GetProperty(name).GetProperty("file").GetString().Should().Be(file);
    }

    [Fact]
    public async Task A_Habbo_check_from_the_panel_goes_on_to_a_sync_only_when_it_answered()
    {
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Post, "/api/admin/gamedata/habbo/check"))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
        _fakes.Log.Of("StartAfterCheck").Should().ContainSingle();

        _fakes.Handlers["CheckAsync"] = _ =>
            Task.FromException<HabboCheckResult>(new HttpRequestException("Habbo is down."));

        (await SendAsync(HttpMethod.Post, "/api/admin/gamedata/habbo/check"))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadGateway);
        _fakes.Log.Of("StartAfterCheck").Should().ContainSingle();
    }

    private static AssetJobSnapshot Job() =>
        new()
        {
            Id = Guid.NewGuid(),
            Kind = AssetJobKind.Sync,
            Title = "Sync from habbo.com",
            Status = AssetJobStatus.Running,
            Phase = "Starting",
            Total = 0,
            Done = 0,
            Failed = 0,
            Log = [],
            PlayerId = 1,
            StartedAt = DateTime.UtcNow,
        };

    [Fact]
    public async Task A_nitro_of_the_old_layout_is_kept_repacked_as_the_current_one()
    {
        await _server.StartAsync(Ct);

        var upload = await SendAsync(
            HttpMethod.Post,
            "/api/admin/assets/upload",
            Any("old_chest.nitro", LegacyNitroBundleTests.Legacy("old_chest"))
        );

        upload
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await upload.Content.ReadAsStringAsync(Ct));

        var uploaded = (await JsonAsync(upload)).GetProperty("bundle");

        uploaded.GetProperty("kind").GetString().Should().Be("furniture");
        uploaded.GetProperty("name").GetString().Should().Be("old_chest");

        // The file kept is the zip the client reads, its spritesheet beside its asset data.
        var file = await SendAsync(
            HttpMethod.Get,
            "/api/admin/assets/bundles/furniture/old_chest/file"
        );
        var bundle = NitroBundle.Read(await file.Content.ReadAsByteArrayAsync(Ct));

        bundle
            .Files.Keys.Should()
            .BeEquivalentTo("old_chest.json", "old_chest.png", "old_chest_spritesheet.json");
        bundle.AssetData("old_chest")!.ContainsKey("spritesheet").Should().BeFalse();

        // Kept with a kind given, too.
        var withKind = new MultipartFormDataContent
        {
            {
                new ByteArrayContent(LegacyNitroBundleTests.Legacy("old_box")),
                "file",
                "old_box.nitro"
            },
            { new StringContent("furniture"), "kind" },
        };
        var kept = await SendAsync(HttpMethod.Post, "/api/admin/assets/bundles", withKind);

        kept.StatusCode.Should().Be(HttpStatusCode.OK, await kept.Content.ReadAsStringAsync(Ct));
        NitroBundle
            .IsNitro(
                await (
                    await SendAsync(
                        HttpMethod.Get,
                        "/api/admin/assets/bundles/furniture/old_box/file"
                    )
                ).Content.ReadAsByteArrayAsync(Ct)
            )
            .Should()
            .BeTrue();
    }

    [Fact]
    public async Task A_file_uploaded_without_a_kind_is_taken_as_what_its_content_says()
    {
        await _server.StartAsync(Ct);

        async Task<JsonElement> UploadedAsync(string fileName, byte[] data)
        {
            var response = await SendAsync(
                HttpMethod.Post,
                "/api/admin/assets/upload",
                Any(fileName, data)
            );

            response
                .StatusCode.Should()
                .Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));

            return await JsonAsync(response);
        }

        async Task<string?> KindAsync(string fileName, byte[] data)
        {
            var uploaded = await UploadedAsync(fileName, data);

            uploaded.GetProperty("type").GetString().Should().Be("bundle");

            return uploaded.GetProperty("bundle").GetProperty("kind").GetString();
        }

        async Task<string?> GamedataAsync(string fileName, string text)
        {
            var uploaded = await UploadedAsync(fileName, Encoding.UTF8.GetBytes(text));

            uploaded.GetProperty("type").GetString().Should().Be("gamedata");
            uploaded.GetProperty("bundle").ValueKind.Should().Be(JsonValueKind.Null);

            return uploaded.GetProperty("gamedata").GetString();
        }

        // Each kind by what only it carries.
        (await KindAsync("lamp.swf", NitroConverterTests.Swf())).Should().Be("furniture");
        (
            await KindAsync(
                "bear.nitro",
                Nitro(
                    "bear",
                    """{ "type": "bear", "logicType": "pet", "visualizationType": "pet_animated" }"""
                )
            )
        )
            .Should()
            .Be("pet");
        (
            await KindAsync(
                "shirt_U_tee.nitro",
                Nitro(
                    "shirt_U_tee",
                    """{ "type": "shirt_U_tee", "assets": [ { "name": "h_std_ch_3030_0_0" } ] }"""
                )
            )
        )
            .Should()
            .Be("figure");

        // An effect is converted as one: its shadows dropped, as the studio's converter does. One
        // Habbo lists keeps the number its file has.
        await _folder.EffectLibraries.ListHabboAsync([(170, "Duck")], Ct);
        (await KindAsync("Duck.swf", Fixture("Duck.swf"))).Should().Be("effect");
        var duck = await SendAsync(HttpMethod.Get, "/api/admin/assets/bundles/effect/Duck/file");
        NitroBundle
            .Read(await duck.Content.ReadAsByteArrayAsync(Ct))
            .Files["Duck.json"]
            .Should()
            .Equal(Fixture("Duck.nitro-studio.json"));

        // Nothing in it says, but a bundle of its name is furniture already.
        (await KindAsync("broken.nitro", Nitro("broken", """{ "type": "broken" }""")))
            .Should()
            .Be("furniture");

        // Gamedata files are named, not taken, in each form the client has kept them.
        (
            await GamedataAsync(
                "FurnitureData.json",
                """{ "roomitemtypes": { "furnitype": [] }, "wallitemtypes": { "furnitype": [] } }"""
            )
        )
            .Should()
            .Be("furnidata");
        (await GamedataAsync("furnidata.xml", "<furnidata><roomitemtypes/></furnidata>"))
            .Should()
            .Be("furnidata");
        (await GamedataAsync("ProductData.json", """{ "productdata": { "product": [] } }"""))
            .Should()
            .Be("productdata");
        (await GamedataAsync("FigureData.json", """{ "palettes": [], "setTypes": [] }"""))
            .Should()
            .Be("figuredata");
        (
            await GamedataAsync(
                "figuremap.xml",
                """<map><lib id="hh_human_body" revision="1"/></map>"""
            )
        )
            .Should()
            .Be("figuremap");
        (await GamedataAsync("effectmap.xml", """<map><effect id="1" lib="Dance1"/></map>"""))
            .Should()
            .Be("effectmap");
        (
            await GamedataAsync(
                "ExternalTexts.json",
                """{ "furni_chair_name": "Chair", "navigator.title": "Rooms" }"""
            )
        )
            .Should()
            .Be("texts");
        (await GamedataAsync("texts.txt", "furni_chair_name=Chair\nnavigator.title=Rooms\n"))
            .Should()
            .Be("texts");
        (
            await GamedataAsync(
                "renderer-config.json",
                """{ "socket.url": "wss://hotel", "system.pong.manually": true }"""
            )
        )
            .Should()
            .Be("variables");
        (
            await GamedataAsync(
                "variables.txt",
                "flash.client.url=//images/\nclient.starting=Hello\n"
            )
        )
            .Should()
            .Be("variables");

        // What says nothing of what it is is refused as unknown, apart from a file it can't take.
        var mystery = await SendAsync(
            HttpMethod.Post,
            "/api/admin/assets/upload",
            Any("mystery.nitro", Nitro("mystery", """{ "type": "mystery" }"""))
        );
        mystery.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await JsonAsync(mystery)).GetProperty("message").GetString().Should().Contain("mystery");
        (
            await SendAsync(
                HttpMethod.Post,
                "/api/admin/assets/upload",
                Any("notes.txt", "just some words"u8.ToArray())
            )
        )
            .StatusCode.Should()
            .Be(HttpStatusCode.UnprocessableEntity);
        (
            await SendAsync(
                HttpMethod.Post,
                "/api/admin/assets/upload",
                Any("bad name.swf", NitroConverterTests.Swf())
            )
        )
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
        (await SendAsync(HttpMethod.Get, "/api/admin/assets/bundles/furniture/mystery"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);

        _holds = node => node != PermissionNodes.Gamedata.MANAGE;
        (
            await SendAsync(
                HttpMethod.Post,
                "/api/admin/assets/upload",
                Any("lamp.swf", NitroConverterTests.Swf())
            )
        )
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
    }

    /// <summary>A <c>.nitro</c> of just its asset data.</summary>
    private static byte[] Nitro(string name, string json) =>
        NitroBundle
            .Create(
                new Dictionary<string, byte[]> { [$"{name}.json"] = Encoding.UTF8.GetBytes(json) }
            )
            .Write();

    private static byte[] Fixture(string name)
    {
        using var stream = typeof(AssetEndpointsTests).Assembly.GetManifestResourceStream(
            $"Assets.Fixtures.{name}"
        )!;
        using var copy = new MemoryStream();

        stream.CopyTo(copy);

        return copy.ToArray();
    }

    private static MultipartFormDataContent Any(string fileName, byte[] data)
    {
        var file = new ByteArrayContent(data);

        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        return new MultipartFormDataContent { { file, "file", fileName } };
    }

    private static MultipartFormDataContent Upload(string fileName, string kind)
    {
        var file = new ByteArrayContent(NitroConverterTests.Swf());

        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        return new MultipartFormDataContent
        {
            { file, "file", fileName },
            { new StringContent(kind), "kind" },
        };
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        HttpContent? content = null
    )
    {
        var request = new HttpRequestMessage(method, $"http://127.0.0.1:{_port}{path}")
        {
            Content = content,
        };

        request.Headers.Authorization = new("Bearer", "a-session");

        return await _client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
}
