using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Entities.Navigator;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// Rooms as files in the panel. Importing one (<c>/api/admin/rooms/copies</c>) needs
/// <c>admin.rooms.import</c>, takes the file as the QX script or an export writes it, says in words why
/// one is refused, and leaves every build in the command log. Exporting one
/// (<c>/api/admin/rooms/{id}/copy</c>) needs <c>admin.rooms.export</c> and is logged too.
/// </summary>
public sealed class RoomCopyEndpointsTests : IAsyncDisposable
{
    private const int STAFF = 1;
    private const int OWNER = 3;
    private const int CATEGORY = 12;
    private const int PUBLIC_CATEGORY = 30;

    private static readonly RoomCopyPlan PLAN = new()
    {
        Name = "Wired lab",
        Description = "",
        CopiedFrom = "Someone",
        Model = null,
        Width = 5,
        Length = 4,
        FloorItems = 2,
        WallItems = 0,
        WiredBoxes = 1,
        Bots = 0,
        Pets = 0,
        Missing = [new("only_there", 2)],
        Notes = [new("Wired chests come empty", 1)],
    };

    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly HttpClient _client = new();
    private readonly int _port = TestPorts.Free();
    private readonly IHostedService _server;

    private readonly HashSet<string> _refused = [];

    public RoomCopyEndpointsTests()
    {
        _db.Insert(
            new NavigatorFlatCategoryEntity
            {
                Id = CATEGORY,
                Name = "Wired",
                Visible = true,
                Automatic = false,
                StaffOnly = false,
                MinRank = 1,
                OrderNum = 1,
            }
        );
        _fakes.Handlers["GetSessionAsync"] = _ =>
            Task.FromResult<AdminSessionSnapshot?>(
                new AdminSessionSnapshot
                {
                    PlayerId = STAFF,
                    ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
                }
            );
        _fakes.Handlers["HasAsync"] = call =>
            Task.FromResult(!_refused.Contains((string)call.Args[0]!));
        _fakes.Handlers["CreateDbContextAsync"] = _ => _db.CreateDbContextAsync();
        _fakes.Handlers["GetPlayerIdAsync"] = call =>
            Task.FromResult<PlayerId?>((string)call.Args[0]! == "next" ? OWNER : null);
        _fakes.Handlers[nameof(IRoomCopyService.PlanAsync)] = _ =>
            Task.FromResult(RoomCopyOutcome<RoomCopyPlan>.Of(PLAN));
        _fakes.Handlers[nameof(IRoomCopyService.BuildAsync)] = call =>
            Task.FromResult(
                RoomCopyOutcome<BuiltRoomCopy>.Of(
                    new(new RoomId(77), ((RoomCopyTarget)call.Args[1]!).Name, PLAN)
                )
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
        _db.Dispose();
    }

    [Fact]
    public async Task Without_the_import_node_nothing_is_read_or_built()
    {
        _refused.Add(PermissionNodes.Admin.ROOMS_IMPORT);
        await _server.StartAsync(Ct);

        (await SendAsync("/preview", Body())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync("", Body())).Status.Should().Be(HttpStatusCode.Forbidden);
        _fakes.Log.Of(nameof(IRoomCopyService.PlanAsync)).Should().BeEmpty();
        _fakes.Log.Of(nameof(IRoomCopyService.BuildAsync)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_scripts_file_is_read_whole_and_the_plan_answered()
    {
        await _server.StartAsync(Ct);

        var (status, answer) = await SendAsync("/preview", Body());

        status.Should().Be(HttpStatusCode.OK);
        answer.GetProperty("name").GetString().Should().Be("Wired lab");
        answer.GetProperty("missing")[0].GetProperty("name").GetString().Should().Be("only_there");
        answer.GetProperty("notes")[0].GetProperty("count").GetInt32().Should().Be(1);

        var copy = (RoomCopy)
            _fakes.Log.Of(nameof(IRoomCopyService.PlanAsync)).Should().ContainSingle().Which.Args[
                0
            ]!;
        (copy.Format, copy.Room!.Name, copy.Model!.DoorY)
            .Should()
            .Be((RoomCopy.FORMAT, "WIRED TEST", 10));
        copy.FloorItems.Should().HaveCount(244);
        copy.FloorItems.Count(x => x.Wired is not null).Should().Be(195);
    }

    [Fact]
    public async Task A_room_is_built_for_the_named_player_and_is_in_the_command_log()
    {
        await _server.StartAsync(Ct);

        var (status, answer) = await SendAsync("", Body());

        status.Should().Be(HttpStatusCode.OK);
        answer.GetProperty("roomId").GetInt32().Should().Be(77);

        var target = (RoomCopyTarget)
            _fakes.Log.Of(nameof(IRoomCopyService.BuildAsync)).Should().ContainSingle().Which.Args[
                1
            ]!;
        target
            .Should()
            .Be(
                new RoomCopyTarget
                {
                    OwnerId = OWNER,
                    Name = "My lab",
                    CategoryId = CATEGORY,
                    BuilderId = STAFF,
                }
            );

        await using var db = await _db.CreateDbContextAsync(Ct);
        var log = await db.CommandLogs.AsNoTracking().SingleAsync(Ct);
        (log.Command, log.Arguments, log.PlayerEntityId)
            .Should()
            .Be(("room", $"copy {OWNER} My lab as 77", STAFF));
    }

    [Fact]
    public async Task What_cannot_be_built_is_refused_in_words()
    {
        await _server.StartAsync(Ct);

        await RefusedAsync("/preview", new JsonObject(), "Send the room file as JSON.");
        await RefusedAsync(
            "/preview",
            new JsonObject { ["copy"] = new JsonObject { ["floorItems"] = "many" } },
            "That is not a room file"
        );
        await RefusedAsync(
            "/preview",
            new JsonObject { ["copy"] = new JsonObject { ["floorItems"] = null } },
            "That is not a room file"
        );
        await RefusedAsync("", Body(x => x["ownerName"] = " "), "Name the player");
        await RefusedAsync("", Body(x => x["categoryId"] = 99), "Pick a navigator category");
        await RefusedAsync(
            "",
            Body(x => x["ownerName"] = "nobody"),
            "There is no player called nobody.",
            HttpStatusCode.NotFound
        );
        _fakes.Log.Of(nameof(IRoomCopyService.BuildAsync)).Should().BeEmpty();

        _fakes.Handlers[nameof(IRoomCopyService.BuildAsync)] = _ =>
            Task.FromResult(RoomCopyOutcome<BuiltRoomCopy>.Refused("The owner has enough rooms."));
        await RefusedAsync("", Body(), "The owner has enough rooms.");

        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.CommandLogs.AsNoTracking().SingleAsync(Ct))
            .Arguments.Should()
            .Be($"copy {OWNER} My lab", "a refused build is logged too");
    }

    [Fact]
    public async Task A_room_built_into_a_Public_tab_category_needs_no_room_category_but_the_Public_tabs_permission()
    {
        _db.Insert(new NavigatorPublicCategoryEntity { Id = PUBLIC_CATEGORY, Name = "Games" });
        BuiltRoomRow();
        await _server.StartAsync(Ct);

        static void Public(JsonObject body, int id)
        {
            body["categoryId"] = 0;
            body["publicCategoryId"] = id;
        }

        _refused.Add(PermissionNodes.Navigator.PUBLIC_MANAGE);
        await RefusedAsync(
            "",
            Body(x => Public(x, PUBLIC_CATEGORY)),
            "You can't change the navigator's Public tab.",
            HttpStatusCode.Forbidden
        );
        _refused.Clear();
        await RefusedAsync("", Body(x => Public(x, 99)), "There is no Public tab category 99");
        await RefusedAsync("", Body(x => x["categoryId"] = 0), "Pick a navigator category");
        _fakes.Log.Of(nameof(IRoomCopyService.BuildAsync)).Should().BeEmpty();

        var (status, answer) = await SendAsync("", Body(x => Public(x, PUBLIC_CATEGORY)));

        status.Should().Be(HttpStatusCode.OK, answer.ToString());

        ((RoomCopyTarget)_fakes.Log.Of(nameof(IRoomCopyService.BuildAsync)).Single().Args[1]!)
            .CategoryId.Should()
            .Be(0, "the room is in no room category");

        await using var db = await _db.CreateDbContextAsync(Ct);
        var listed = await db.NavigatorPublicRooms.AsNoTracking().SingleAsync(Ct);
        (listed.CategoryEntityId, listed.RoomEntityId, listed.AddedBy)
            .Should()
            .Be((PUBLIC_CATEGORY, 77, STAFF), "the built room is listed, by who built it");
    }

    /// <summary>The row the (faked) build would have made: room 77, the owner's, on a model.</summary>
    private void BuiltRoomRow()
    {
        _db.Insert(
            new PlayerEntity
            {
                Id = OWNER,
                Name = "next",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        _db.Insert(
            new RoomModelEntity
            {
                Id = 1,
                Name = "model",
                Model = "00\r00",
                DoorX = 0,
                DoorY = 0,
                DoorRotation = Rotation.North,
                Enabled = true,
                Custom = false,
            }
        );
        _db.Insert(
            new RoomEntity
            {
                Id = 77,
                Name = "My lab",
                PlayerEntityId = OWNER,
                RoomModelEntityId = 1,
                DoorMode = RoomDoorModeType.Open,
                UsersNow = 0,
                PlayersMax = 25,
                WallHeight = -1,
                HideWalls = false,
                AllowBlocking = false,
                AllowPets = true,
                AllowPetsEat = true,
                ThicknessWall = RoomThicknessType.Normal,
                ThicknessFloor = RoomThicknessType.Normal,
                TradeType = RoomTradeModeType.Disabled,
                MuteType = ModSettingType.Owner,
                KickType = ModSettingType.Owner,
                BanType = ModSettingType.Owner,
                ChatFloodType = ChatFloodSensitivityType.Minimal,
                PlayerEntity = null!,
                RoomModelEntity = null!,
            }
        );
    }

    [Fact]
    public async Task An_exported_room_is_a_file_the_import_takes_and_is_in_the_command_log()
    {
        var room = JsonSerializer.Deserialize<RoomCopy>(
            Body()["copy"]!.ToJsonString(),
            JsonSerializerOptions.Web
        )!;
        _fakes.Handlers[nameof(IRoomCopyService.ExportAsync)] = call =>
            Task.FromResult((RoomId)call.Args[0]! == new RoomId(77) ? room : null);
        await _server.StartAsync(Ct);

        using var answer = await ExportAsync(77);
        var file = await answer.Content.ReadAsStringAsync(Ct);

        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        answer.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        file.Should().NotContain(":null", "what a furni has none of is left out");

        (await SendAsync("/preview", Body(x => x["copy"] = JsonNode.Parse(file))))
            .Status.Should()
            .Be(HttpStatusCode.OK);
        _fakes
            .Log.Of(nameof(IRoomCopyService.PlanAsync))
            .Should()
            .ContainSingle()
            .Which.Args[0]
            .Should()
            .BeEquivalentTo(room);

        await using var db = await _db.CreateDbContextAsync(Ct);
        var log = await db.CommandLogs.AsNoTracking().SingleAsync(Ct);
        (log.Command, log.Arguments, log.PlayerEntityId)
            .Should()
            .Be(("room", "export 77 WIRED TEST", STAFF));
    }

    [Fact]
    public async Task A_room_is_exported_with_the_export_node_only_and_when_there_is_one()
    {
        await _server.StartAsync(Ct);

        using (var none = await ExportAsync(5))
            none.StatusCode.Should().Be(HttpStatusCode.NotFound);

        _refused.Add(PermissionNodes.Admin.ROOMS_EXPORT);

        using (var refused = await ExportAsync(77))
            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        _fakes
            .Log.Of(nameof(IRoomCopyService.ExportAsync))
            .Should()
            .ContainSingle("the refused one is never read");
    }

    private async Task<HttpResponseMessage> ExportAsync(int room)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"http://127.0.0.1:{_port}/api/admin/rooms/{room}/copy"
        );
        request.Headers.Authorization = new("Bearer", "token");

        return await _client.SendAsync(request, Ct);
    }

    private async Task RefusedAsync(
        string path,
        JsonObject body,
        string why,
        HttpStatusCode status = HttpStatusCode.BadRequest
    )
    {
        var answer = await SendAsync(path, body);

        answer.Status.Should().Be(status);
        answer.Body.GetProperty("message").GetString().Should().Contain(why);
    }

    /// <summary>The request the panel sends, around a file the script wrote.</summary>
    private static JsonObject Body(Action<JsonObject>? change = null)
    {
        using var stream = typeof(RoomCopyEndpointsTests).Assembly.GetManifestResourceStream(
            "Rooms.Fixtures.room-copy-wired-test.json"
        )!;
        var body = new JsonObject
        {
            ["copy"] = JsonNode.Parse(stream),
            ["ownerName"] = "next",
            ["name"] = "My lab",
            ["categoryId"] = CATEGORY,
        };

        change?.Invoke(body);

        return body;
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(
        string path,
        JsonObject body
    )
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"http://127.0.0.1:{_port}/api/admin/rooms/copies{path}"
        )
        {
            Content = new StringContent(
                body.ToJsonString(),
                System.Text.Encoding.UTF8,
                "application/json"
            ),
        };

        request.Headers.Authorization = new("Bearer", "a-session");

        var response = await _client.SendAsync(request, Ct);

        return (
            response.StatusCode,
            JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement
        );
    }
}
