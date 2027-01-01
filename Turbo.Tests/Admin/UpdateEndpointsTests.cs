using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Operations.Configuration;
using Turbo.Operations.Updates;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Updates;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// Updating the hotel from the panel (<c>/api/admin/updates</c>) over the real service and a folder an updater left
/// its files in: what staff see of it, and what the updater gets to read.
/// </summary>
public sealed class UpdateEndpointsTests : IAsyncDisposable
{
    private const string STATUS = """
        {
          "listens": true, "checkedAt": "2026-12-01T04:55:00Z",
          "version": {
            "state": "available", "branch": "stable",
            "live": "1111111111", "liveAt": "2026-11-28T05:02:00Z", "newest": "2222222222", "newestAt": "2026-11-30T12:00:00Z",
            "commits": [ { "repository": "turbo-admin", "commit": "3333333333", "title": "Show <b>updates</b>", "at": "2026-11-30T11:00:00Z" } ],
            "commitCount": 4, "restarts": true, "message": ""
          },
          "running": null,
          "last": { "outcome": "updated", "at": "2026-11-28T05:02:00Z", "by": "", "message": "", "log": "20261128-050000.log" }
        }
        """;

    private readonly string _folder = Directory.CreateTempSubdirectory("turbo-updates").FullName;
    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly HttpClient _client = new();
    private readonly int _port = TestPorts.Free();
    private readonly IHostedService _server;

    /// <summary>The nodes the staff member holds.</summary>
    private Func<string, bool> _holds = _ => true;

    public UpdateEndpointsTests()
    {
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
            NullLoggerFactory.Instance,
            configure: services =>
                services.AddSingleton<IHotelUpdates>(
                    new HotelUpdates(
                        new TestOptionsMonitor<UpdatesConfig>(
                            new UpdatesConfig { Directory = _folder, LogKilobytes = 1 }
                        ),
                        new CapturingLogger<IHotelUpdates>()
                    )
                )
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.StopAsync(CancellationToken.None);
        _db.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Staff_without_the_node_neither_see_nor_start_an_update()
    {
        _holds = node => node != PermissionNodes.Admin.SERVER_UPDATE;
        Updater("status.json", STATUS);
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Get, "")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Post, "", new { anyway = true }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Put, "/automatic", new { enabled = false }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        File.Exists(Path.Combine(_folder, "request.json")).Should().BeFalse();
    }

    [Fact]
    public async Task What_the_updater_says_is_shown_and_an_update_is_asked_of_it_once()
    {
        Updater("status.json", STATUS);
        await _server.StartAsync(Ct);

        var status = await JsonAsync(await SendAsync(HttpMethod.Get, ""));
        var version = status.GetProperty("version");

        status.GetProperty("listens").GetBoolean().Should().BeTrue();
        status.GetProperty("running").ValueKind.Should().Be(JsonValueKind.Null);
        status.GetProperty("last").GetProperty("outcome").GetString().Should().Be("updated");
        version.GetProperty("state").GetString().Should().Be("available");
        version
            .GetProperty("commits")[0]
            .GetProperty("repository")
            .GetString()
            .Should()
            .Be("turbo-admin");

        var asked = await JsonAsync(await SendAsync(HttpMethod.Post, "", new { anyway = true }));

        asked.GetProperty("asked").GetBoolean().Should().BeTrue();

        var request = JsonDocument
            .Parse(await File.ReadAllTextAsync(Path.Combine(_folder, "request.json"), Ct))
            .RootElement;

        request.GetProperty("kind").GetString().Should().Be("update");
        request.GetProperty("anyway").GetBoolean().Should().BeTrue();

        (await SendAsync(HttpMethod.Post, "", new { }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict);
        Log().Should().Equal(("anyway", "completed"), ("", "failed"));
    }

    [Fact]
    public async Task The_step_of_the_update_under_way_is_shown()
    {
        Updater(
            "status.json",
            """{ "listens": true, "version": { "state": "failed", "branch": "stable", "live": "1", "newest": "2" }, "running": { "since": "2026-12-01T05:00:00Z", "by": "Billie" } }"""
        );
        Updater("step", "backingUp\n");
        await _server.StartAsync(Ct);

        var status = await JsonAsync(await SendAsync(HttpMethod.Get, ""));
        var running = status.GetProperty("running");

        // What the updater leaves out is nothing, not an error.
        status.GetProperty("version").GetProperty("commits").GetArrayLength().Should().Be(0);
        running.GetProperty("step").GetString().Should().Be("backingUp");
        running.GetProperty("by").GetString().Should().Be("Billie");
        (await SendAsync(HttpMethod.Post, "", new { }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Without_an_updater_that_listens_nothing_is_asked()
    {
        await _server.StartAsync(Ct);

        var status = await JsonAsync(await SendAsync(HttpMethod.Get, ""));

        status.GetProperty("listens").GetBoolean().Should().BeFalse();
        status.GetProperty("version").ValueKind.Should().Be(JsonValueKind.Null);
        (await SendAsync(HttpMethod.Post, "", new { }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict);
        Directory.GetFiles(_folder).Should().BeEmpty();
    }

    [Fact]
    public async Task What_updates_by_itself_is_set_for_the_updater_to_read()
    {
        Updater("status.json", STATUS);
        await _server.StartAsync(Ct);

        var set = await JsonAsync(
            await SendAsync(HttpMethod.Put, "/automatic", new { enabled = true, at = "05:00" })
        );

        set.GetProperty("automatic").GetBoolean().Should().BeTrue();
        set.GetProperty("at").GetString().Should().Be("05:00");
        (await File.ReadAllTextAsync(Path.Combine(_folder, "settings.json"), Ct))
            .Should()
            .Be("""{"automatic":true,"at":"05:00"}""");

        (
            await SendAsync(
                HttpMethod.Put,
                "/automatic",
                new { enabled = true, at = "5 in the morning" }
            )
        )
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
        Log().Should().Equal(("automatic on at 05:00", "completed"));
    }

    [Fact]
    public async Task The_end_of_an_updates_log_is_shown_and_no_other_file()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "logs"));
        Updater("status.json", STATUS);
        Updater(
            "logs/20261128-050000.log",
            string.Join('\n', Enumerable.Range(0, 400).Select(x => $"line {x}"))
        );
        await _server.StartAsync(Ct);

        var text = (await JsonAsync(await SendAsync(HttpMethod.Get, "/logs/20261128-050000.log")))
            .GetProperty("text")
            .GetString()!;

        text.Should().StartWith("line ").And.EndWith("line 399");
        text.Length.Should().BeLessThanOrEqualTo(1024);

        foreach (var name in new[] { "..%2Fstatus.json", "status.json", "20261129-050000.log" })
            (await SendAsync(HttpMethod.Get, $"/logs/{name}"))
                .StatusCode.Should()
                .Be(HttpStatusCode.NotFound);
    }

    private void Updater(string name, string text) =>
        File.WriteAllText(Path.Combine(_folder, name), text);

    private (string Arguments, string Outcome)[] Log()
    {
        using var db = _db.CreateDbContext();

        db.CommandLogs.Should().OnlyContain(x => x.Command == "update" && x.Source == "panel");

        return
        [
            .. db.CommandLogs.OrderBy(x => x.Id).ToList().Select(x => (x.Arguments, x.Outcome)),
        ];
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body = null
    )
    {
        var request = new HttpRequestMessage(
            method,
            $"http://127.0.0.1:{_port}/api/admin/updates{path}"
        );

        if (body is not null)
            request.Content = new StringContent(
                JsonSerializer.Serialize(body),
                Encoding.UTF8,
                "application/json"
            );

        request.Headers.Authorization = new("Bearer", "a-session");

        return await _client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
}
