using System.Collections.Immutable;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Authentication;
using Turbo.Database.Context;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Players.Accounts;
using Turbo.Primitives.Action;
using Turbo.Primitives.Authentication;
using Turbo.Primitives.Bots.Snapshots;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.WebApi;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Rooms.Providers;
using Turbo.Tests.Support;
using Turbo.Web.Accounts;
using Turbo.Web.Configuration;
using Turbo.Web.Discord;
using Turbo.Web.Sessions;
using Xunit;

namespace Turbo.Tests.Web;

/// <summary>
/// The public Web API's Wired Variables endpoints (Habbo's OpenAPI document, tag "Wired
/// Variables") over real HTTP against a live room holding a "Variable Global Add-on: Web API"
/// (<c>wf_xtra_var_web_api</c>, Flash <c>VariablesWebApiAddon</c>): the keys its box issues,
/// reading and writing values as 64-bit decimal strings, wall and Builders Club ids, batches,
/// profiles, mass deletion and the per-room limits.
/// </summary>
public sealed class WiredWebApiTests : IAsyncDisposable
{
    private const int ROOM = 1;
    private const int ADDON = 2;
    private const int FURNI_VAR = 3;
    private const int USER_VAR = 4;
    private const int GLOBAL_VAR = 5;
    private const int CHAIR = 10;
    private const int WALL_LAMP = 11;
    private const int PLAYER_INDEX = 7;

    // The room calls every player WiredRoom.Enter seats 100 + their room index.
    private const int PLAYER_ID = 100 + PLAYER_INDEX;

    private readonly WiredRoom _room = new(8, 8);
    private readonly SqliteDb _db = new();
    private readonly ManualTimeProvider _clock = new();
    private readonly int _port;
    private readonly IHostedService _server;
    private readonly HttpClient _http;
    private readonly WebConfig _config;
    private long _nowMs;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public WiredWebApiTests()
        : this(new WiredApiConfig()) { }

    private WiredWebApiTests(WiredApiConfig wiredApi, PublicApiConfig? publicApi = null)
    {
        _port = TestPorts.Free();

        _config = new WebConfig
        {
            Enabled = true,
            Url = $"http://127.0.0.1:{_port}",
            WiredApi = wiredApi,
            PublicApi = publicApi ?? new PublicApiConfig(),
        };
        _room.Harness.Fakes.Instances[(typeof(IRoomGrain), (long)ROOM)] = _room.Harness.Room;
        NothingToReadButFurni(_room);
        // The room under test is loaded; any other room is asleep until a call wakes it.
        _room.Harness.Fakes.Handlers["GetActiveRoomIdsAsync"] = _ =>
            Task.FromResult(ImmutableArray.Create(new RoomId(ROOM)));
        InsertRoom();
        _server = Build();
        _http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_port}") };
    }

    [Fact]
    public async Task A_room_without_the_add_on_has_no_api_and_an_unknown_room_is_not_found()
    {
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Get, "/api/public/rooms/1/variables", read: "x"))
            .Should()
            .Be((403, "wired.variables.api_disabled"));
        (await SendAsync(HttpMethod.Get, "/api/public/rooms/999/variables", read: "x"))
            .Should()
            .Be((404, "room.not_found"));
    }

    [Fact]
    public async Task The_box_only_saves_keys_it_issued_and_hides_them_from_others()
    {
        var addon = _room.AddBox<WiredAddonVariablesWebApi>(ADDON, 0, 0, "wf_xtra_var_web_api");
        var read = await IssueAsync(true);

        (
            await _room.SaveWithResultAsync<UpdateAddonMessage>(
                ADDON,
                intParams: [0],
                stringParam: "chosen-by-hand\t"
            )
        )
            .ErrorKey.Should()
            .Be(WiredSaveErrors.INVALID_API_KEYS);
        (await _room.SaveAsync<UpdateAddonMessage>(ADDON, intParams: [1], stringParam: read + "\t"))
            .Should()
            .BeTrue();

        addon.ReadKey.Should().Be(read);
        // "Allow mass deletion" needs a write key (VariablesWebApiAddon.readIntParamsFromForm).
        addon.AllowsBulkDelete.Should().BeFalse();
        addon.GetPickupConfirmation()!.BodyKey.Should().Be("wiredfurni.web_api.pickup.body");
    }

    [Fact]
    public async Task Only_the_last_generated_key_saves_and_a_saved_key_revokes_the_old_one()
    {
        var (read, write) = await SetUpAsync();
        var first = await IssueAsync(true);
        var last = await IssueAsync(true);

        (
            await _room.SaveWithResultAsync<UpdateAddonMessage>(
                ADDON,
                intParams: [1],
                stringParam: first + "	" + write
            )
        )
            .ErrorKey.Should()
            .Be(WiredSaveErrors.INVALID_API_KEYS);
        (
            await _room.SaveAsync<UpdateAddonMessage>(
                ADDON,
                intParams: [1],
                stringParam: last + "	" + write
            )
        )
            .Should()
            .BeTrue();

        (await SendAsync(HttpMethod.Get, "/api/public/rooms/1/variables", read: read))
            .Should()
            .Be((403, "wired.variables.key_invalid"));
        (await SendAsync(HttpMethod.Get, "/api/public/rooms/1/variables", read: last))
            .Status.Should()
            .Be(200);
    }

    [Fact]
    public async Task Keys_are_checked_and_values_keep_all_64_bits()
    {
        var (read, write) = await SetUpAsync();

        (await SendAsync(HttpMethod.Get, "/api/public/rooms/1/variables"))
            .Should()
            .Be((403, "wired.variables.key_missing"));
        (await SendAsync(HttpMethod.Get, "/api/public/rooms/1/variables", read: write))
            .Should()
            .Be((403, "wired.variables.key_invalid"));

        var list = await JsonAsync(HttpMethod.Get, "/api/public/rooms/1/variables", read: read);

        list!["users"]!.AsArray().Select(x => (string)x!).Should().Equal("points");
        list["furni"]!.AsArray().Select(x => (string)x!).Should().Equal("hp");
        list["global"]!.AsArray().Select(x => (string)x!).Should().Equal("round");

        // 2^53 + 1: a JSON number would lose it, the decimal string keeps it.
        var put = await JsonAsync(
            HttpMethod.Put,
            $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}",
            write: write,
            body: """{"value":"9007199254740993"}"""
        );

        put!["value"]!.GetValue<string>().Should().Be("9007199254740993");
        put["creation_time"]!.GetValue<string>().Should().EndWith("Z");
        (
            await JsonAsync(
                HttpMethod.Get,
                $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}",
                read: read
            )
        )!["value"]!
            .GetValue<string>()
            .Should()
            .Be("9007199254740993");
        (
            await SendAsync(
                HttpMethod.Put,
                $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}",
                write: read,
                body: """{"value":"1"}"""
            )
        )
            .Should()
            .Be((403, "wired.variables.key_invalid"));
        (
            await SendAsync(
                HttpMethod.Put,
                $"/api/public/rooms/1/variables/furni/hp/users/{CHAIR}",
                write: write,
                body: """{"value":"1"}"""
            )
        )
            .Should()
            .Be((400, "wired.variables.invalid_target"));
        (
            await SendAsync(
                HttpMethod.Put,
                $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}",
                write: write,
                body: """{"value":"1.5"}"""
            )
        )
            .Should()
            .Be((400, "wired.variables.invalid_value"));
        (
            await SendAsync(
                HttpMethod.Delete,
                $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}",
                write: write
            )
        )
            .Should()
            .Be((204, null));
        (
            await SendAsync(
                HttpMethod.Get,
                $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}",
                read: read
            )
        )
            .Should()
            .Be((404, "wired.variables.not_found"));
    }

    [Fact]
    public async Task A_list_starts_at_page_1_and_page_0_is_refused()
    {
        var (read, write) = await SetUpAsync();

        await JsonAsync(
            HttpMethod.Put,
            $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}",
            write: write,
            body: """{"value":"7"}"""
        );

        var page = await JsonAsync(
            HttpMethod.Get,
            "/api/public/rooms/1/variables/furni/hp/furni?page=1&size=2",
            read: read
        );

        page!["page"]!.GetValue<int>().Should().Be(1);
        page["items"]!.AsArray().Should().ContainSingle();
        (
            await SendAsync(
                HttpMethod.Get,
                "/api/public/rooms/1/variables/furni/hp/furni?page=0&size=2",
                read: read
            )
        )
            .Should()
            .Be((400, "wired.variables.invalid_value"));
    }

    [Theory]
    [InlineData("size=0")]
    [InlineData("size=101")]
    [InlineData("size=ten")]
    [InlineData("page=one")]
    [InlineData("order_by=name")]
    [InlineData("order_dir=up")]
    public async Task A_list_with_a_query_the_document_does_not_allow_is_refused(string query)
    {
        var (read, _) = await SetUpAsync();

        (
            await SendAsync(
                HttpMethod.Get,
                $"/api/public/rooms/1/variables/furni/hp/furni?{query}",
                read: read
            )
        )
            .Should()
            .Be((400, "wired.variables.invalid_value"));
    }

    [Fact]
    public async Task Wall_items_go_by_their_positive_id_and_globals_are_patched()
    {
        var (read, write) = await SetUpAsync();

        (
            await JsonAsync(
                HttpMethod.Put,
                $"/api/public/rooms/1/variables/furni/hp/wall-items/{WALL_LAMP}",
                write: write,
                body: """{"value":"-4"}"""
            )
        )!["value"]!
            .GetValue<string>()
            .Should()
            .Be("-4");
        // A wall item is not a floor furni.
        (
            await SendAsync(
                HttpMethod.Get,
                $"/api/public/rooms/1/variables/furni/hp/furni/{WALL_LAMP}",
                read: read
            )
        )
            .Should()
            .Be((404, "wired.variables.not_found"));

        (
            await JsonAsync(
                HttpMethod.Patch,
                "/api/public/rooms/1/variables/global/round",
                write: write,
                body: """{"value":"3"}"""
            )
        )!["value"]!
            .GetValue<string>()
            .Should()
            .Be("3");
        (
            await JsonAsync(
                HttpMethod.Get,
                "/api/public/rooms/1/variables_profile/global",
                read: read
            )
        )!["variables"]!["round"]!["value"]!
            .GetValue<string>()
            .Should()
            .Be("3");
    }

    [Fact]
    public async Task A_batch_answers_every_operation_with_its_op_id()
    {
        var (read, write) = await SetUpAsync();

        var results = (
            await JsonAsync(
                HttpMethod.Post,
                "/api/public/rooms/1/variables/user/points/batch",
                read: read,
                write: write,
                body: $$$"""
                {"requests":[
                  {"op_id":"put","method":"PUT","path":"users/{{{PLAYER_ID}}}","body":{"value":"7"}},
                  {"op_id":"get","method":"GET","path":"users/{{{PLAYER_ID}}}"},
                  {"op_id":"bad","method":"GET","path":"furni/{{{CHAIR}}}"},
                  {"method":"DELETE","path":"users/{{{PLAYER_ID}}}"}
                ]}
                """
            )
        )!["results"]!.AsArray();

        results.Select(x => (string?)x!["op_id"]).Should().Equal("put", "get", "bad", null);
        results.Select(x => (int)x!["status"]!).Should().Equal(200, 200, 400, 204);
        results[1]!["body"]!["value"]!.GetValue<string>().Should().Be("7");
        results[2]!["error"]!["code"]!
            .GetValue<string>()
            .Should()
            .Be("wired.variables.invalid_target");

        var tooMany = new JsonArray([
            .. Enumerable
                .Range(0, 51)
                .Select(_ =>
                    (JsonNode)new JsonObject { ["method"] = "GET", ["path"] = $"users/{PLAYER_ID}" }
                ),
        ]);

        (
            await SendAsync(
                HttpMethod.Post,
                "/api/public/rooms/1/variables/user/points/batch",
                read: read,
                write: write,
                body: new JsonObject { ["requests"] = tooMany }.ToJsonString()
            )
        )
            .Should()
            .Be((400, "wired.variables.batch_limit_exceeded"));
    }

    [Theory]
    [InlineData("[1]")]
    [InlineData("\"7\"")]
    [InlineData("7")]
    [InlineData("null")]
    [InlineData("{\"value\":[1]}")]
    public async Task A_body_of_the_wrong_shape_is_refused_as_invalid(string body)
    {
        var (read, write) = await SetUpAsync();

        foreach (
            var (method, path) in new[]
            {
                (HttpMethod.Put, $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}"),
                (HttpMethod.Patch, $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}"),
                (HttpMethod.Patch, "/api/public/rooms/1/variables/global/round"),
                (HttpMethod.Post, "/api/public/rooms/1/variables/bulk-delete"),
                (HttpMethod.Post, "/api/public/rooms/1/variables/user/points/batch"),
                (HttpMethod.Patch, "/api/public/rooms/1/variables_profile/global"),
                (HttpMethod.Patch, $"/api/public/rooms/1/variables_profile/furni/furni/{CHAIR}"),
            }
        )
            (await SendAsync(method, path, read, write, body))
                .Status.Should()
                .Be(400, $"{method} {path} with {body}");

        // A batch whose operations are not objects answers each one as invalid.
        var results = (
            await JsonAsync(
                HttpMethod.Post,
                "/api/public/rooms/1/variables/user/points/batch",
                read: read,
                write: write,
                body: $$"""{"requests":[{{body}},{"method":"PUT","path":"users/{{PLAYER_ID}}","body":[1]}]}"""
            )
        )!["results"]!.AsArray();

        results.Select(x => (int)x!["status"]!).Should().Equal(400, 400);
    }

    [Fact]
    public async Task Profiles_list_what_an_entity_holds_and_patch_several_at_once()
    {
        var (read, write) = await SetUpAsync();

        var profile = await JsonAsync(
            HttpMethod.Patch,
            $"/api/public/rooms/1/variables_profile/user/users/{PLAYER_ID}",
            write: write,
            body: """{"variables":{"points":"12"}}"""
        );

        profile!["user"]!["id"]!.GetValue<int>().Should().Be(PLAYER_ID);
        profile["variables"]!["points"]!["value"]!.GetValue<string>().Should().Be("12");
        (
            await JsonAsync(
                HttpMethod.Patch,
                $"/api/public/rooms/1/variables_profile/user/users/{PLAYER_ID}",
                write: write,
                body: """{"variables":{"points":null}}"""
            )
        )!["variables"]!
            .AsObject()
            .Should()
            .BeEmpty();
        (
            await SendAsync(
                HttpMethod.Get,
                "/api/public/rooms/1/variables_profile/furni/furni/12345",
                read: read
            )
        )
            .Should()
            .Be((404, "wired.variables.entity_not_found"));
        (
            await JsonAsync(
                HttpMethod.Get,
                $"/api/public/rooms/1/variables/user/points/users/count",
                read: read
            )
        )!["count"]!
            .GetValue<int>()
            .Should()
            .Be(0);
    }

    [Fact]
    public async Task A_profile_patch_with_a_refused_change_changes_nothing()
    {
        const int FLAG_VAR = 6;
        var (read, write) = await SetUpAsync();
        var profilePath = $"/api/public/rooms/1/variables_profile/user/users/{PLAYER_ID}";

        // A user variable without a value is only held or not: a number cannot be written to it.
        await AddVariableAsync<WiredVariableUser>(
            FLAG_VAR,
            5,
            4,
            "wf_var_user",
            [(int)WiredAvailabilityType.UserActive, 0],
            "flag"
        );
        await JsonAsync(
            HttpMethod.Patch,
            profilePath,
            write: write,
            body: """{"variables":{"points":"5","flag":"1"}}"""
        );

        (
            await SendAsync(
                HttpMethod.Patch,
                profilePath,
                write: write,
                body: """{"variables":{"points":"9","flag":"3"}}"""
            )
        )
            .Should()
            .Be((403, "wired.variables.operation_not_allowed"));
        (await JsonAsync(HttpMethod.Get, profilePath, read: read))!["variables"]!["points"]![
            "value"
        ]!
            .GetValue<string>()
            .Should()
            .Be("5");
    }

    [Fact]
    public async Task A_pointer_variable_has_no_target_for_the_api()
    {
        const int POINTER_VAR = 6;
        var (read, write) = await SetUpAsync();

        await AddVariableAsync<WiredVariablePointer>(
            POINTER_VAR,
            5,
            4,
            "wf_var_pointer",
            [(int)WiredVariableTargetType.User],
            "aimed"
        );

        (await JsonAsync(HttpMethod.Get, "/api/public/rooms/1/variables", read: read))!["users"]!
            .AsArray()
            .Select(x => x!.GetValue<string>())
            .Should()
            .Equal("points");
        (
            await SendAsync(
                HttpMethod.Put,
                $"/api/public/rooms/1/variables/user/aimed/users/{PLAYER_ID}",
                write: write,
                body: """{"value":"1"}"""
            )
        )
            .Should()
            .Be((404, "wired.variables.not_found"));
    }

    [Fact]
    public async Task A_body_past_the_limit_in_bytes_is_refused_whole()
    {
        await using var limited = new WiredWebApiTests(new WiredApiConfig { MaxBodyBytes = 16 });
        var (_, write) = await limited.SetUpAsync();
        var path = $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}";

        // 16 characters but 18 bytes (an é takes two in UTF-8): counted in characters it fitted.
        (await limited.SendAsync(HttpMethod.Put, path, write: write, body: """{"value":"5"} éé"""))
            .Status.Should()
            .Be(413);
        (await limited.SendAsync(HttpMethod.Put, path, write: write, body: """{"value":"5"}   """))
            .Status.Should()
            .Be(200);
    }

    [Fact]
    public async Task Mass_deletion_empties_the_named_variables_when_the_box_allows_it()
    {
        var (read, write) = await SetUpAsync();
        var hp = $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}";

        await JsonAsync(HttpMethod.Put, hp, write: write, body: """{"value":"3"}""");

        (
            await SendAsync(
                HttpMethod.Post,
                "/api/public/rooms/1/variables/bulk-delete",
                write: write,
                body: """{"variables":["hp"]}"""
            )
        )
            .Status.Should()
            .Be(204);
        (await SendAsync(HttpMethod.Get, hp, read: read))
            .Should()
            .Be((404, "wired.variables.not_found"));
    }

    [Fact]
    public async Task A_batch_needs_both_keys()
    {
        var (read, write) = await SetUpAsync();
        const string BATCH = "/api/public/rooms/1/variables/user/points/batch";
        var body = $$"""{"requests":[{"method":"GET","path":"users/{{PLAYER_ID}}"}]}""";

        (await SendAsync(HttpMethod.Post, BATCH, read: read, body: body))
            .Should()
            .Be((403, "wired.variables.key_missing"));
        (await SendAsync(HttpMethod.Post, BATCH, write: write, body: body))
            .Should()
            .Be((403, "wired.variables.key_missing"));
    }

    [Fact]
    public async Task Mass_deletion_only_works_when_the_box_allows_it()
    {
        var (_, write) = await SetUpAsync(allowBulkDelete: false);

        (
            await SendAsync(
                HttpMethod.Post,
                "/api/public/rooms/1/variables/bulk-delete",
                write: write,
                body: """{"variables":["hp"]}"""
            )
        )
            .Should()
            .Be((403, "wired.variables.bulk_delete_not_enabled"));
    }

    [Fact]
    public async Task Each_room_has_its_own_limit_per_kind_of_call()
    {
        await using var limited = new WiredWebApiTests(
            new WiredApiConfig
            {
                Writes = new WiredApiLimit { PerMinute = 120, Burst = 2 },
            }
        );
        var (_, write) = await limited.SetUpAsync();
        var path = $"/api/public/rooms/1/variables/furni/hp/furni/{CHAIR}";
        var body = """{"value":"1"}""";

        (await limited.SendAsync(HttpMethod.Put, path, write: write, body: body))
            .Status.Should()
            .Be(200);
        (await limited.SendAsync(HttpMethod.Put, path, write: write, body: body))
            .Status.Should()
            .Be(200);
        (await limited.SendAsync(HttpMethod.Put, path, write: write, body: body))
            .Should()
            .Be((429, "wired.variables.too_many_requests"));

        // The 10-second burst window runs on the server's clock, so a slow test run cannot open it.
        limited._clock.Advance(TimeSpan.FromSeconds(9.9));
        (await limited.SendAsync(HttpMethod.Put, path, write: write, body: body))
            .Status.Should()
            .Be(429);
        limited._clock.Advance(TimeSpan.FromSeconds(0.1));
        (await limited.SendAsync(HttpMethod.Put, path, write: write, body: body))
            .Status.Should()
            .Be(200);
    }

    [Fact]
    public async Task A_room_that_is_not_loaded_is_only_woken_by_a_call_with_its_add_ons_key()
    {
        const int ASLEEP = 2;
        const int WITHOUT_ADDON = 3;

        _db.Insert(NewRoom(ASLEEP, "Asleep"));
        _db.Insert(NewRoom(WITHOUT_ADDON, "No add-on"));
        _db.Insert(AddonDefinition());
        _db.Insert(StoredAddon(50, ASLEEP, "stored-read\tstored-write"));
        _room.Harness.Fakes.Handlers["HandleWiredWebApiAsync"] = _ =>
            Task.FromResult(new WiredWebApiResponse(200, "{}"));
        await _server.StartAsync(Ct);

        var asleep = $"/api/public/rooms/{ASLEEP}/variables";

        (await SendAsync(HttpMethod.Get, asleep)).Should().Be((403, "wired.variables.key_missing"));
        (await SendAsync(HttpMethod.Get, asleep, read: "guessed"))
            .Should()
            .Be((403, "wired.variables.key_invalid"));
        (await SendAsync(HttpMethod.Get, asleep, read: "stored-write"))
            .Should()
            .Be((403, "wired.variables.key_invalid"));
        (
            await SendAsync(
                HttpMethod.Put,
                $"/api/public/rooms/{ASLEEP}/variables/furni/hp/furni/{CHAIR}",
                write: "stored-read",
                body: """{"value":"1"}"""
            )
        )
            .Should()
            .Be((403, "wired.variables.key_invalid"));
        (await SendAsync(HttpMethod.Get, $"/api/public/rooms/{WITHOUT_ADDON}/variables", read: "x"))
            .Should()
            .Be((403, "wired.variables.api_disabled"));
        _room
            .Harness.Fakes.Log.Calls.Should()
            .NotContain(call => call.Interface == typeof(IRoomGrain));

        (await SendAsync(HttpMethod.Get, asleep, read: "stored-read")).Status.Should().Be(200);
        _room
            .Harness.Fakes.Log.Of("HandleWiredWebApiAsync")
            .Should()
            .ContainSingle()
            .Which.Interface.Should()
            .Be(typeof(IRoomGrain));
    }

    /// <summary>
    /// A room nobody is in answers with its variables, whether the call wakes it or the directory
    /// lists it with its furni not read yet (up for another room's sake): it reads its add-on,
    /// its variable boxes and what a permanent one keeps, and its bots, for the call. Bug: it
    /// looked for the add-on among the furni it had not read and answered
    /// <c>wired.variables.api_disabled</c>.
    /// </summary>
    [Fact]
    public async Task A_room_nobody_is_in_answers_with_what_its_variables_keep()
    {
        const int EMPTY = 2;
        const int BOT = 30;
        var loads = new RoomLoads();
        var listed = new HashSet<RoomId> { new(ROOM) };

        loads.AddFloorItem(ADDON, 0, 0, "wf_xtra_var_web_api");
        loads.AddFloorItem(FURNI_VAR, 5, 5, "wf_var_furni");
        loads.AddFloorItem(CHAIR, 2, 2, "default_floor");
        _db.Insert(NewRoom(EMPTY, "Empty"));
        _db.Insert(AddonDefinition());
        _room.Harness.Fakes.Handlers["GetActiveRoomIdsAsync"] = _ =>
            Task.FromResult(ImmutableArray.CreateRange(listed));

        var loaded = NothingToReadButFurni(await loads.LoadAsync(Ct));
        var keys = await SaveKeysAsync(loaded);

        (
            await loaded.SaveAsync<UpdateVariableMessage>(
                FURNI_VAR,
                intParams: [1, (int)WiredAvailabilityType.Persistent],
                stringParam: "hp"
            )
        )
            .Should()
            .BeTrue();
        await loaded
            .Harness.Module<RoomWiredSystem>()
            .ProcessWiredAsync(_nowMs += 10_000, dormant: false, Ct);
        _db.Insert(StoredAddon(50, EMPTY, keys.Read + "\t" + keys.Write));
        await _server.StartAsync(Ct);

        var value = $"/api/public/rooms/{EMPTY}/variables/furni/hp/furni/{CHAIR}";

        listed.Add(new RoomId(EMPTY));
        _room.Harness.Fakes.Instances[(typeof(IRoomGrain), (long)EMPTY)] = loaded.Harness.Room;
        (await JsonAsync(HttpMethod.Put, value, write: keys.Write, body: """{"value":"42"}"""))
            .Should()
            .NotBeNull();

        // Everyone has left: the room unloads, and a call wakes it.
        await loads.UnloadAsync(Ct);
        listed.Remove(new RoomId(EMPTY));
        _room.Harness.Fakes.Instances[(typeof(IRoomGrain), (long)EMPTY)] = NothingToReadButFurni(
            loads.Activate()
        ).Harness.Room;

        var list = await JsonAsync(
            HttpMethod.Get,
            $"/api/public/rooms/{EMPTY}/variables",
            read: keys.Read
        );

        list!["furni"]!.AsArray().Select(x => (string)x!).Should().Equal("hp");
        (await JsonAsync(HttpMethod.Get, value, read: keys.Read))!["value"]!
            .GetValue<string>()
            .Should()
            .Be("42");

        // Up again for another room's sake, the directory lists it before anything is read; a
        // bot left standing in it is read with the furni.
        await loads.UnloadAsync(Ct);
        listed.Add(new RoomId(EMPTY));
        _room.Harness.Fakes.Instances[(typeof(IRoomGrain), (long)EMPTY)] = KeepingABot(
            loads.Activate(),
            BOT
        ).Harness.Room;

        (await JsonAsync(HttpMethod.Get, value, read: keys.Read))!["value"]!
            .GetValue<string>()
            .Should()
            .Be("42");
        (
            await JsonAsync(
                HttpMethod.Get,
                $"/api/public/rooms/{EMPTY}/variables_profile/user/bots/{BOT}",
                read: keys.Read
            )
        )!["bot"]!["name"]!
            .GetValue<string>()
            .Should()
            .Be("Doorman");
    }

    [Fact]
    public async Task With_two_add_ons_the_one_with_the_lowest_id_holds_the_keys()
    {
        const int LOWER_ADDON = 1;
        var (read, _) = await SetUpAsync();

        _room.AddBox<WiredAddonVariablesWebApi>(LOWER_ADDON, 0, 1, "wf_xtra_var_web_api");
        var lowerRead = (
            await _room.Harness.Room.GenerateWiredWebApiKeyAsync(
                ActionContext.CreateForSystem(ROOM),
                LOWER_ADDON,
                true,
                Ct
            )
        )!;
        (
            await _room.SaveAsync<UpdateAddonMessage>(
                LOWER_ADDON,
                intParams: [0],
                stringParam: lowerRead + "	"
            )
        )
            .Should()
            .BeTrue();

        // Every call answers with the same box, whichever the room lists first.
        for (var i = 0; i < 3; i++)
        {
            (await SendAsync(HttpMethod.Get, "/api/public/rooms/1/variables", read: lowerRead))
                .Status.Should()
                .Be(200);
            (await SendAsync(HttpMethod.Get, "/api/public/rooms/1/variables", read: read))
                .Should()
                .Be((403, "wired.variables.key_invalid"));
        }
    }

    [Fact]
    public async Task Refused_calls_count_against_their_caller_not_the_rooms_limit()
    {
        await using var limited = new WiredWebApiTests(
            new WiredApiConfig
            {
                SimpleReads = new WiredApiLimit { PerMinute = 300, Burst = 2 },
                Failures = new WiredApiLimit { PerMinute = 60, Burst = 3 },
            }
        );
        var (read, _) = await limited.SetUpAsync();
        const string PATH = "/api/public/rooms/1/variables";

        for (var i = 0; i < 2; i++)
            (await limited.SendAsync(HttpMethod.Get, PATH, read: "guessed"))
                .Should()
                .Be((403, "wired.variables.key_invalid"));

        // The room's own allowance is untouched by them.
        (await limited.SendAsync(HttpMethod.Get, PATH, read: read)).Status.Should().Be(200);
        (await limited.SendAsync(HttpMethod.Get, PATH, read: read)).Status.Should().Be(200);
        (await limited.RetryAfterAsync(PATH, read)).Should().Be((429, true));

        // A guesser is slowed down once out of refusals, told when to come back.
        (await limited.SendAsync(HttpMethod.Get, PATH, read: "guessed"))
            .Should()
            .Be((403, "wired.variables.key_invalid"));
        (await limited.RetryAfterAsync(PATH, "guessed")).Should().Be((429, true));
    }

    [Fact]
    public async Task Any_site_may_call_from_a_browser_unless_the_hotel_lists_its_own()
    {
        const string EXPLORER = "https://wired.habbo.com";
        const string OTHER = "https://example.com";
        await using var listed = new WiredWebApiTests(
            new WiredApiConfig { AllowedOrigins = [EXPLORER] }
        );
        var (listedRead, _) = await listed.SetUpAsync();
        var (read, _) = await SetUpAsync();

        // By default any site, as Habbo's API answered (browser check, 2026-10-20), with the key
        // headers allowed and never credentials.
        foreach (var origin in new[] { EXPLORER, OTHER })
        {
            using (var preflight = await CrossSiteAsync(HttpMethod.Options, origin, null))
            {
                ((int)preflight.StatusCode).Should().Be(204);
                preflight.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
                string.Join(",", preflight.Headers.GetValues("Access-Control-Allow-Headers"))
                    .Should()
                    .Contain("X-Wired-Read-Key")
                    .And.Contain("X-Wired-Write-Key");
                preflight.Headers.Contains("Access-Control-Allow-Credentials").Should().BeFalse();
            }

            using var call = await CrossSiteAsync(HttpMethod.Get, origin, read);

            ((int)call.StatusCode).Should().Be(200);
            call.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
        }

        // A hotel that lists its sites lets those alone.
        using (var call = await listed.CrossSiteAsync(HttpMethod.Get, EXPLORER, listedRead))
            call.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(EXPLORER);

        using (var other = await listed.CrossSiteAsync(HttpMethod.Options, OTHER, null))
            other.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
    }

    [Fact]
    public async Task Any_site_may_read_a_public_room_from_a_browser_unless_the_hotel_lists_its_own()
    {
        const string EXPLORER = "https://wired.habbo.com";
        const string OTHER = "https://example.com";
        await using var listed = new WiredWebApiTests(
            new WiredApiConfig(),
            new PublicApiConfig { AllowedOrigins = [EXPLORER] }
        );
        await listed._server.StartAsync(Ct);
        await _server.StartAsync(Ct);

        // By default any site, as Habbo's API answered GET rooms/80462556 from wired.habbo.com and
        // example.com (browser check, 2026-10-20); a not-found too, so the page can tell.
        foreach (var origin in new[] { EXPLORER, OTHER })
        foreach (var path in new[] { "/api/public/rooms/1", "/api/public/users/999/rooms" })
        {
            using var call = await PublicCrossSiteAsync(path, origin);

            call.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
            call.Headers.Contains("Access-Control-Allow-Credentials").Should().BeFalse();
        }

        // A hotel that lists its sites lets those alone.
        using (var call = await listed.PublicCrossSiteAsync("/api/public/rooms/1", EXPLORER))
            call.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(EXPLORER);

        using (var other = await listed.PublicCrossSiteAsync("/api/public/rooms/1", OTHER))
        {
            ((int)other.StatusCode).Should().Be(200);
            other.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
        }
    }

    [Fact]
    public async Task Batched_writes_share_a_budget_a_minute_and_reads_are_free()
    {
        await using var limited = new WiredWebApiTests(
            new WiredApiConfig { BatchWriteBudgetPerMinute = 3 }
        );
        var (read, write) = await limited.SetUpAsync();
        var put = new JsonObject
        {
            ["method"] = "PUT",
            ["path"] = $"users/{PLAYER_ID}",
            ["body"] = new JsonObject { ["value"] = "1" },
        };
        var get = new JsonObject { ["method"] = "GET", ["path"] = $"users/{PLAYER_ID}" };

        var results = (
            await limited.JsonAsync(
                HttpMethod.Post,
                "/api/public/rooms/1/variables/user/points/batch",
                read: read,
                write: write,
                body: new JsonObject
                {
                    ["requests"] = new JsonArray(
                        put.DeepClone(),
                        put.DeepClone(),
                        put.DeepClone(),
                        put.DeepClone(),
                        get.DeepClone()
                    ),
                }.ToJsonString()
            )
        )!["results"]!.AsArray();

        // The fourth write is over the budget and answered on its own; the read still runs.
        results.Select(x => (int)x!["status"]!).Should().Equal(200, 200, 200, 429, 200);
        results[3]!["error"]!["code"]!
            .GetValue<string>()
            .Should()
            .Be("wired.variables.too_many_requests");
        // A profile PATCH spends from the same budget, so it is refused whole.
        (
            await limited.SendAsync(
                HttpMethod.Patch,
                $"/api/public/rooms/1/variables_profile/user/users/{PLAYER_ID}",
                write: write,
                body: """{"variables":{"points":"2"}}"""
            )
        )
            .Should()
            .Be((429, "wired.variables.too_many_requests"));
    }

    [Fact]
    public async Task A_player_who_is_away_is_found_by_name_or_unique_id_with_their_profile()
    {
        var (read, write) = await SetUpAsync();

        _db.Insert(
            new PlayerEntity
            {
                Id = PLAYER_ID,
                Name = "bob",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        await AddVariableAsync<WiredVariableUser>(
            6,
            6,
            5,
            "wf_var_user",
            [(int)WiredAvailabilityType.Persistent, 1],
            "coins"
        );
        await JsonAsync(
            HttpMethod.Put,
            $"/api/public/rooms/1/variables/user/coins/users/{PLAYER_ID}",
            write: write,
            body: """{"value":"5"}"""
        );
        Leave(PLAYER_INDEX);

        foreach (var query in new[] { "name=BOB", $"unique_id={PLAYER_ID}" })
        {
            var profile = await JsonAsync(
                HttpMethod.Get,
                $"/api/public/rooms/1/variables_profile/user/users?{query}",
                read: read
            );

            profile!["user"]!["id"]!.GetValue<int>().Should().Be(PLAYER_ID);
            profile["user"]!["name"]!.GetValue<string>().Should().Be("bob");
            profile["user"]!["unique_id"]!.GetValue<string>().Should().Be($"{PLAYER_ID}");
            profile["variables"]!["coins"]!["value"]!.GetValue<string>().Should().Be("5");
        }

        (
            await JsonAsync(
                HttpMethod.Get,
                $"/api/public/rooms/1/variables_profile/user/users/{PLAYER_ID}",
                read: read
            )
        )!["user"]!["name"]!
            .GetValue<string>()
            .Should()
            .Be("bob");
        // alice exists but holds nothing permanent here: no profile.
        (
            await SendAsync(
                HttpMethod.Get,
                "/api/public/rooms/1/variables_profile/user/users?name=alice",
                read: read
            )
        )
            .Should()
            .Be((404, "wired.variables.entity_not_found"));
    }

    [Fact]
    public async Task A_public_room_and_a_players_rooms_answer_as_the_official_api_does()
    {
        _db.Insert(NewRoom(2, "Hidden", doorMode: RoomDoorModeType.Invisible));
        _db.Insert(
            NewRoom(
                3,
                "Shy",
                doorMode: RoomDoorModeType.Locked,
                hideOwner: true,
                tags: "games,chill"
            )
        );
        await _server.StartAsync(Ct);

        var (status, room) = await RawAsync(
            HttpMethod.Get,
            "/api/public/rooms/1",
            null,
            null,
            null
        );

        // Field order of an official client capture of GET rooms/80462556 (2026-10-16).
        status.Should().Be(200);
        room!
            .AsObject()
            .Select(x => x.Key)
            .Should()
            .Equal(
                "id",
                "name",
                "description",
                "creationTime",
                "tags",
                "maximumVisitors",
                "showOwnerName",
                "ownerName",
                "ownerUniqueId",
                "categories",
                "rating",
                "publicRoom",
                "doorMode",
                "uniqueId"
            );
        room["id"]!.GetValue<int>().Should().Be(ROOM);
        room["name"]!.GetValue<string>().Should().Be("Variables");
        room["creationTime"]!
            .GetValue<string>()
            .Should()
            .MatchRegex(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.000\+00:00$");
        room["publicRoom"]!.GetValue<bool>().Should().BeFalse();
        room["doorMode"]!.GetValue<string>().Should().Be("open");
        room["maximumVisitors"]!.GetValue<int>().Should().Be(25);
        room["ownerName"]!.GetValue<string>().Should().Be("alice");
        room["ownerUniqueId"]!.GetValue<string>().Should().Be("1");
        room["uniqueId"]!.GetValue<string>().Should().Be("1");

        // Invisible rooms are not public; a hidden owner is not named.
        (await SendAsync(HttpMethod.Get, "/api/public/rooms/2")).Should().Be((404, "not-found"));

        var shy = (await RawAsync(HttpMethod.Get, "/api/public/rooms/3", null, null, null)).Item2!;

        shy["showOwnerName"]!.GetValue<bool>().Should().BeFalse();
        shy.AsObject().ContainsKey("ownerName").Should().BeFalse();
        shy["doorMode"]!.GetValue<string>().Should().Be("doorbell");
        shy["tags"]!.AsArray().Select(x => (string)x!).Should().Equal("games", "chill");

        var owned = (
            await RawAsync(HttpMethod.Get, "/api/public/users/1/rooms", null, null, null)
        ).Item2!.AsArray();

        owned.Select(x => (int)x!["id"]!).Should().Equal(1, 3);
        (await SendAsync(HttpMethod.Get, "/api/public/users/999/rooms"))
            .Should()
            .Be((404, "not-found"));
        (await RawAsync(HttpMethod.Get, "/api/public/users/hhus-x/rooms", null, null, null))
            .Item2!.ToJsonString()
            .Should()
            .Be("""{"errors":[{"param":"id","msg":"user.invalid_id","value":"hhus-x"}]}""");

        _db.Insert(new PlayerSettingsEntity { PlayerEntityId = 1, ProfileHidden = true });

        // A hidden profile is not found, not an empty list.
        (await SendAsync(HttpMethod.Get, "/api/public/users/1/rooms"))
            .Should()
            .Be((404, "not-found"));
    }

    private void Leave(int roomIndex)
    {
        _room.Harness.State.AvatarsByObjectId.Remove(roomIndex);
        _room.Harness.State.AvatarsByPlayerId.Remove(100 + roomIndex);
    }

    private async Task<(string read, string write)> SetUpAsync(bool allowBulkDelete = true)
    {
        _room.Enter(PLAYER_INDEX, 1, 1);
        _room.AddFloorItem(CHAIR, 2, 2);
        _room.AddWallItem(WALL_LAMP);
        await AddVariableAsync<WiredVariableFurni>(
            FURNI_VAR,
            5,
            5,
            "wf_var_furni",
            [1, (int)WiredAvailabilityType.RoomActive],
            "hp"
        );
        await AddVariableAsync<WiredVariableUser>(
            USER_VAR,
            5,
            6,
            "wf_var_user",
            [(int)WiredAvailabilityType.UserActive, 1],
            "points"
        );
        await AddVariableAsync<WiredVariableRoom>(
            GLOBAL_VAR,
            5,
            7,
            "wf_var_room",
            [(int)WiredAvailabilityType.RoomActive],
            "round"
        );

        _room.AddBox<WiredAddonVariablesWebApi>(ADDON, 0, 0, "wf_xtra_var_web_api");
        var keys = await SaveKeysAsync(_room, allowBulkDelete);

        await _server.StartAsync(Ct);

        return keys;
    }

    /// <summary>
    /// A room that keeps no pets or bots: a call reads its furni, and finds nothing else to read
    /// (the fake loader has no list to give).
    /// </summary>
    private static WiredRoom NothingToReadButFurni(WiredRoom room)
    {
        room.Harness.State.IsPetsLoaded = true;
        room.Harness.State.IsBotsLoaded = true;

        return room;
    }

    /// <summary>A room that keeps a bot where it was left, and no pets: a call reads it with the furni.</summary>
    private static WiredRoom KeepingABot(WiredRoom room, int botId)
    {
        room.Harness.Room.UseAvatarProvider(
            new RoomAvatarProvider(Options.Create(new BotConfig()))
        );
        room.Harness.Fakes.Handlers["LoadPetsByRoomIdAsync"] = _ =>
            Task.FromResult<IReadOnlyList<PetSnapshot>>([]);
        room.Harness.Fakes.Handlers["LoadBotsByRoomIdAsync"] = _ =>
            Task.FromResult<IReadOnlyList<BotSnapshot>>([
                new BotSnapshot
                {
                    Id = botId,
                    OwnerId = new PlayerId(1),
                    OwnerName = "alice",
                    RoomId = new RoomId(2),
                    Name = "Doorman",
                    Motto = "",
                    Figure = "hd-180-1",
                    Gender = AvatarGenderType.Male,
                    X = 3,
                    Y = 3,
                    Z = new Altitude(0),
                    Rotation = Rotation.South,
                    FreeRoam = false,
                    ChatText = "",
                    AutoChat = false,
                    ChatDelaySeconds = 30,
                    MixSentences = false,
                    DanceType = AvatarDanceType.None,
                },
            ]);

        return room;
    }

    /// <summary>The add-on of <paramref name="room"/> saved with a read and a write key it issued.</summary>
    private static async Task<(string Read, string Write)> SaveKeysAsync(
        WiredRoom room,
        bool allowBulkDelete = true
    )
    {
        var read = await IssueAsync(room, true);
        var write = await IssueAsync(room, false);

        (
            await room.SaveAsync<UpdateAddonMessage>(
                ADDON,
                intParams: [allowBulkDelete ? 1 : 0],
                stringParam: read + "\t" + write
            )
        )
            .Should()
            .BeTrue();

        return (read, write);
    }

    private Task<string> IssueAsync(bool isReadKey) => IssueAsync(_room, isReadKey);

    private static async Task<string> IssueAsync(WiredRoom room, bool isReadKey) =>
        (
            await room.Harness.Room.GenerateWiredWebApiKeyAsync(
                ActionContext.CreateForSystem(ROOM),
                ADDON,
                isReadKey,
                Ct
            )
        )!;

    private async Task AddVariableAsync<T>(
        int id,
        int x,
        int y,
        string logic,
        int[] intParams,
        string name
    )
        where T : FurnitureWiredVariableLogic
    {
        var box = _room.AddBox<T>(id, x, y, logic);

        (await _room.SaveAsync<UpdateVariableMessage>(id, intParams: intParams, stringParam: name))
            .Should()
            .BeTrue();
        await box.LoadWiredAsync(Ct);
        await _room
            .Harness.Module<RoomWiredSystem>()
            .OnRoomEventAsync(
                new Turbo.Primitives.Rooms.Events.Wired.RoomWiredStackChangedEvent
                {
                    RoomId = ROOM,
                    CausedBy = ActionContext.CreateForSystem(ROOM),
                    StackIds = [_room.Map.ToIdx(x, y)],
                },
                Ct
            );
        await _room
            .Harness.Module<RoomWiredSystem>()
            .ProcessWiredAsync(_nowMs += 10_000, dormant: false, Ct);
    }

    private async Task<(int Status, string? Error)> SendAsync(
        HttpMethod method,
        string path,
        string? read = null,
        string? write = null,
        string? body = null
    )
    {
        var (status, json) = await RawAsync(method, path, read, write, body);

        return (status, json?["error"]?.GetValue<string>());
    }

    private async Task<JsonNode?> JsonAsync(
        HttpMethod method,
        string path,
        string? read = null,
        string? write = null,
        string? body = null
    )
    {
        var (status, json) = await RawAsync(method, path, read, write, body);

        status.Should().Be(200, json?.ToJsonString());

        return json;
    }

    private async Task<HttpResponseMessage> CrossSiteAsync(
        HttpMethod method,
        string origin,
        string? read
    )
    {
        using var request = new HttpRequestMessage(method, "/api/public/rooms/1/variables");
        request.Headers.Add("Origin", origin);

        if (read is not null)
            request.Headers.Add("X-Wired-Read-Key", read);
        else
        {
            request.Headers.Add("Access-Control-Request-Method", "GET");
            request.Headers.Add("Access-Control-Request-Headers", "x-wired-read-key");
        }

        return await _http.SendAsync(request, Ct);
    }

    private async Task<HttpResponseMessage> PublicCrossSiteAsync(string path, string origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Origin", origin);

        return await _http.SendAsync(request, Ct);
    }

    /// <summary>A GET's status and whether it says when to try again (<c>Retry-After</c>, in whole seconds).</summary>
    private async Task<(int Status, bool HasRetryAfter)> RetryAfterAsync(string path, string read)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Wired-Read-Key", read);

        using var response = await _http.SendAsync(request, Ct);

        return (
            (int)response.StatusCode,
            response.Headers.RetryAfter?.Delta is { TotalSeconds: >= 1 }
        );
    }

    private static FurnitureDefinitionEntity AddonDefinition() =>
        new()
        {
            Id = 1,
            SpriteId = 1,
            Name = "wf_xtra_var_web_api",
            ProductType = ProductType.Floor,
            FurniCategory = FurnitureCategory.Default,
            Logic = "wf_xtra_var_web_api",
            Width = 1,
            Length = 1,
            StackHeight = 1,
            CanStack = true,
            CanWalk = false,
            CanSit = false,
            CanLay = false,
            CanRecycle = false,
            CanTrade = false,
            CanGroup = false,
            CanSell = false,
        };

    /// <summary>A Web API add-on as a room that is not loaded keeps it: its keys in its stored wired data.</summary>
    private static FurnitureEntity StoredAddon(int id, int roomId, string keys) =>
        new()
        {
            Id = id,
            PlayerEntityId = 1,
            FurnitureDefinitionEntityId = 1,
            RoomEntityId = roomId,
            ExtraData = new JsonObject
            {
                ["wired"] = new JsonObject
                {
                    ["intParams"] = new JsonArray(0),
                    ["stringParam"] = keys,
                },
            }.ToJsonString(),
        };

    private async Task<(int, JsonNode?)> RawAsync(
        HttpMethod method,
        string path,
        string? read,
        string? write,
        string? body
    )
    {
        using var request = new HttpRequestMessage(method, path);

        if (read is not null)
            request.Headers.Add("X-Wired-Read-Key", read);

        if (write is not null)
            request.Headers.Add("X-Wired-Write-Key", write);

        if (body is not null)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await _http.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);

        return ((int)response.StatusCode, text.Length == 0 ? null : JsonNode.Parse(text));
    }

    private void InsertRoom()
    {
        _db.Insert(
            new PlayerEntity
            {
                Id = 1,
                Name = "alice",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Female,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        _db.Insert(
            new RoomModelEntity
            {
                Id = 1,
                Name = "model_a",
                Model = "00\r00",
                DoorX = 0,
                DoorY = 0,
                DoorRotation = Rotation.North,
                Enabled = true,
                Custom = false,
            }
        );
        _db.Insert(NewRoom(ROOM, "Variables"));
    }

    private static RoomEntity NewRoom(
        int id,
        string name,
        RoomDoorModeType doorMode = RoomDoorModeType.Open,
        bool hideOwner = false,
        string? tags = null
    ) =>
        new()
        {
            Id = id,
            Name = name,
            PlayerEntityId = 1,
            RoomModelEntityId = 1,
            DoorMode = doorMode,
            HideOwner = hideOwner,
            Tags = tags,
            UsersNow = 0,
            PlayersMax = 25,
            WallHeight = -1,
            HideWalls = false,
            ThicknessWall = RoomThicknessType.Normal,
            ThicknessFloor = RoomThicknessType.Normal,
            AllowBlocking = true,
            AllowPets = true,
            AllowPetsEat = true,
            TradeType = RoomTradeModeType.Disabled,
            MuteType = ModSettingType.Owner,
            KickType = ModSettingType.Owner,
            BanType = ModSettingType.Owner,
            ChatFloodType = ChatFloodSensitivityType.Minimal,
            LastActive = DateTime.UtcNow,
            PlayerEntity = null!,
            RoomModelEntity = null!,
        };

    private IHostedService Build()
    {
        IOptions<WebConfig> config = Options.Create(_config);
        var fakes = new Fakes();
        var services = new ServiceCollection();

        services.AddSingleton(config);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<IDbContextFactory<TurboDbContext>>(_db);
        services.AddSingleton(_room.Grains);
        services.AddSingleton(fakes.Create<IOwnerBootstrap>());
        services.AddSingleton(Options.Create(new Turbo.Players.Configuration.OnboardingConfig()));
        services.AddSingleton(Options.Create(new Turbo.Players.Configuration.PlayerConfig()));
        services.AddSingleton<IPlayerNamePolicy>(
            new PlayerNamePolicy(Options.Create(new Turbo.Players.Configuration.PlayerConfig()))
        );
        services.AddSingleton<IPlayerAccountService, PlayerAccountService>();
        services.AddSingleton<ILoginTicketService, LoginTicketService>();
        services.AddSingleton<IPlayPolicies>(new PlayPolicies(NullLogger<PlayPolicies>.Instance));
        services.AddSingleton(fakes.Create<ISanctionService>());
        services.AddSingleton<IWordFilter, PassThroughWordFilter>();
        services.AddSingleton(sp => new DiscordOAuthClient(
            new HttpClient(),
            config,
            NullLogger<DiscordOAuthClient>.Instance
        ));
        services.AddSingleton<WebAccounts>();
        services.AddSingleton<WebSessions>();
        services.AddSingleton<PendingSignUps>();

        var serverType = typeof(WebConfig).Assembly.GetType("Turbo.Web.Api.WebApiServer")!;

        return (IHostedService)
            Activator.CreateInstance(
                serverType,
                services.BuildServiceProvider(),
                config,
                NullLoggerFactory.Instance,
                Activator.CreateInstance(typeof(NullLogger<>).MakeGenericType(serverType))
            )!;
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _server.StopAsync(CancellationToken.None);
        _db.Dispose();
    }
}
