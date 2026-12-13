using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Entities.Players;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The panel's room models (<c>/api/admin/content/room-models</c>): seeing them is the content view,
/// changing them needs <c>content.manage</c>, and every change, a refused one too, is in the
/// command log.
/// </summary>
public sealed class RoomModelEndpointsTests : IAsyncDisposable
{
    private const string PATH = "/api/admin/content/room-models";

    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly HttpClient _client = new();
    private readonly int _port;
    private readonly IHostedService _server;

    private Func<string, bool> _holds = _ => true;

    public RoomModelEndpointsTests()
    {
        _port = TestPorts.Free();

        _db.Insert(
            new PlayerEntity
            {
                Id = 1,
                Name = "staff",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );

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
    public async Task Changing_a_model_needs_content_manage_and_every_change_is_logged()
    {
        var model = new
        {
            name = "model_new",
            model = "00\n00",
            doorX = 0,
            doorY = 1,
            doorRotation = 2,
        };

        _holds = node => node != PermissionNodes.Content.MANAGE;
        await _server.StartAsync(Ct);

        var seen = await SendAsync(HttpMethod.Get, PATH);

        seen.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonAsync(seen)).GetProperty("canManage").GetBoolean().Should().BeFalse();
        (await SendAsync(HttpMethod.Post, PATH, model))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);

        (await SendAsync(HttpMethod.Post, $"{PATH}/import", new { models = new[] { model } }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);

        _holds = _ => true;

        var created = await JsonAsync(await SendAsync(HttpMethod.Post, PATH, model));
        var id = created.GetProperty("item").GetProperty("id").GetInt32();

        created.GetProperty("model").GetString().Should().Be("00\n00");
        created.GetProperty("item").GetProperty("tiles").GetInt32().Should().Be(4);

        var refused = await SendAsync(
            HttpMethod.Put,
            $"{PATH}/{id}",
            new
            {
                name = "model_new",
                model = "0?",
                doorX = 0,
                doorY = 0,
                doorRotation = 0,
            }
        );

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await JsonAsync(refused)).GetProperty("message").GetString().Should().Contain("read");
        (await SendAsync(HttpMethod.Get, $"{PATH}/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Delete, $"{PATH}/{id}"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NoContent);
        (await SendAsync(HttpMethod.Get, $"{PATH}/{id}"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);

        var file = await JsonAsync(await SendAsync(HttpMethod.Get, $"{PATH}/export"));

        file.GetProperty("models").GetArrayLength().Should().Be(0);

        var imported = await JsonAsync(
            await SendAsync(
                HttpMethod.Post,
                $"{PATH}/import",
                new { models = new object[] { model, new { name = "bad", model = "?" } } }
            )
        );

        imported.GetProperty("added").GetInt32().Should().Be(1);
        imported
            .GetProperty("refused")
            .EnumerateArray()
            .Select(x => x.GetProperty("name").GetString())
            .Should()
            .Equal("bad");
        (await JsonAsync(await SendAsync(HttpMethod.Get, $"{PATH}/export")))
            .GetProperty("models")[0]
            .GetProperty("doorY")
            .GetInt32()
            .Should()
            .Be(1);
        (await SendAsync(HttpMethod.Post, $"{PATH}/import", new { models = Array.Empty<object>() }))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);

        var list = await JsonAsync(await SendAsync(HttpMethod.Get, PATH));

        list.GetProperty("canManage").GetBoolean().Should().BeTrue();
        list.GetProperty("total").GetInt32().Should().Be(1);

        await using var db = await _db.CreateDbContextAsync(Ct);
        db.CommandLogs.OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Command,
                x.Arguments,
                x.Outcome,
            })
            .ToList()
            .Should()
            .BeEquivalentTo(
                [
                    new
                    {
                        Command = "room",
                        Arguments = $"model add {id} model_new",
                        Outcome = "completed",
                    },
                    new
                    {
                        Command = "room",
                        Arguments = $"model save {id} model_new",
                        Outcome = "refused",
                    },
                    new
                    {
                        Command = "room",
                        Arguments = $"model delete {id}",
                        Outcome = "completed",
                    },
                    new
                    {
                        Command = "room",
                        Arguments = "model import 1 added 0 changed 0 kept 1 refused",
                        Outcome = "completed",
                    },
                    new
                    {
                        Command = "room",
                        Arguments = "model import 0",
                        Outcome = "refused",
                    },
                ],
                options => options.WithStrictOrdering()
            );
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body = null
    )
    {
        var request = new HttpRequestMessage(method, $"http://127.0.0.1:{_port}{path}");

        request.Headers.Authorization = new("Bearer", "a-session");

        if (body is not null)
            request.Content = JsonContent.Create(body);

        return await _client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
}
