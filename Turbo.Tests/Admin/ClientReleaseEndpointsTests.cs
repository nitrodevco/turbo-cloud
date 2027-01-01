using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.ClientReleases;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Players.Permissions;
using Turbo.Tests.ClientReleases;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The hotel's client from the panel (<c>/api/admin/client</c>), over the real service and
/// protocol: what staff may do, and what each route answers and logs.
/// What a deploy does is in <see cref="ClientReleaseTests"/>, and building from the repository in
/// <see cref="ClientRepositoryTests"/>.
/// </summary>
public sealed class ClientReleaseEndpointsTests : IAsyncDisposable
{
    private const string PANEL = "/api/admin/client";

    private readonly ClientGitHost _git = new();
    private readonly ClientReleaseHotel _hotel;
    private readonly HttpClient _client = new();
    private readonly int _port = TestPorts.Free();
    private readonly IHostedService _server;

    /// <summary>The nodes the staff member holds.</summary>
    private Func<string, bool> _holds = _ => true;

    public ClientReleaseEndpointsTests()
    {
        _hotel = new ClientReleaseHotel(_git);
        _hotel.Fakes.Handlers["GetSessionAsync"] = _ =>
            Task.FromResult<AdminSessionSnapshot?>(
                new AdminSessionSnapshot
                {
                    PlayerId = 1,
                    ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
                }
            );
        _hotel.Fakes.Handlers["HasAsync"] = call => Task.FromResult(_holds((string)call.Args[0]!));
        _hotel.Fakes.Handlers["CreateDbContextAsync"] = _ => _hotel.Db.CreateDbContextAsync();

        (_server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{_port}",
            _hotel.Fakes,
            NullLoggerFactory.Instance,
            configure: services =>
            {
                services.AddSingleton(_hotel.Protocol);
                services.AddSingleton<IClientReleaseService>(_hotel.Service);
            }
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IPacketProtocol Protocol => _hotel.Protocol;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.StopAsync(CancellationToken.None);
        await _hotel.Service.StopAsync(CancellationToken.None);
        _hotel.Dispose();
        await _git.DisposeAsync();
    }

    [Fact]
    public async Task Staff_set_a_target_up_and_see_the_client_that_goes_live_there()
    {
        var folder = await _hotel.AddTargetAsync("made-here", Ct);
        await _hotel.Service.DeleteTargetAsync(1, Ct);
        await _server.StartAsync(Ct);

        var made = await JsonAsync(
            await SendAsync(
                HttpMethod.Post,
                $"{PANEL}/targets",
                new
                {
                    name = "Play",
                    protocol = "folder",
                    remotePath = folder,
                    publicUrl = "https://made-here.test",
                }
            )
        );
        var target = made.GetProperty("targets")[0];

        target.GetProperty("name").GetString().Should().Be("Play");
        target.GetProperty("revision").ValueKind.Should().Be(JsonValueKind.Null);
        made.GetProperty("release").ValueKind.Should().Be(JsonValueKind.Null);

        _hotel.Shuffles(true);
        (await _hotel.DeployAsync("one", Ct)).Error.Should().BeNull();

        var after = await JsonAsync(await SendAsync(HttpMethod.Get, PANEL));
        var release = after.GetProperty("release");

        after.GetProperty("revision").GetString().Should().Be(Protocol.Revision);
        after.GetProperty("shuffleOnRelease").GetBoolean().Should().BeTrue();
        release.GetProperty("build").GetString().Should().Be("one");
        release.GetProperty("source").GetString().Should().Be("repository");
        release.GetProperty("revision").GetString().Should().Be(Protocol.Revision);
        after
            .GetProperty("targets")[0]
            .GetProperty("revision")
            .GetString()
            .Should()
            .Be(Protocol.Revision);
        Log().Should().Equal(("add target", "completed"));
    }

    [Fact]
    public async Task What_is_not_there_or_does_not_fit_is_said_and_logged()
    {
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Post, $"{PANEL}/build", new { }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict);
        (await SendAsync(HttpMethod.Post, $"{PANEL}/targets", new { name = "x", protocol = "smb" }))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
        (await SendAsync(HttpMethod.Post, $"{PANEL}/targets/4/test"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);

        Log().Should().Equal(("build and deploy", "failed"), ("add target", "failed"));
    }

    [Fact]
    public async Task Staff_who_may_only_see_settings_see_the_client_and_change_nothing()
    {
        _holds = node => node is PermissionNodes.Admin.PANEL or PermissionNodes.Admin.SETTINGS_VIEW;
        await _server.StartAsync(Ct);

        var status = await JsonAsync(await SendAsync(HttpMethod.Get, PANEL));

        status.GetProperty("canManage").GetBoolean().Should().BeFalse();

        foreach (
            var (method, path) in new[]
            {
                (HttpMethod.Post, "build"),
                (HttpMethod.Get, "repository/commits"),
                (HttpMethod.Post, "job/cancel"),
                (HttpMethod.Post, "imager/restart"),
                (HttpMethod.Put, "imager/address"),
                (HttpMethod.Post, "targets"),
                (HttpMethod.Put, "targets/1"),
                (HttpMethod.Delete, "targets/1"),
                (HttpMethod.Post, "targets/1/test"),
                (HttpMethod.Post, "targets/1/forget-host-key"),
            }
        )
            (await SendAsync(method, $"{PANEL}/{path}", new { }))
                .StatusCode.Should()
                .Be(HttpStatusCode.Forbidden, path);
    }

    [Fact]
    public async Task The_imagers_address_is_the_panels_and_the_clients_at_once()
    {
        const string ADDRESS = "https://play.test/imager";
        await _server.StartAsync(Ct);

        var status = await JsonAsync(
            await SendAsync(HttpMethod.Put, $"{PANEL}/imager/address", new { url = $"{ADDRESS}/" })
        );

        _hotel
            .Fakes.Log.Calls.Single(x => x.Method == "SaveAsync")
            .Args.Take(2)
            .Should()
            .Equal("Turbo:Admin:ImagerUrl", $"\"{ADDRESS}\"");
        _hotel
            .Fakes.Log.Calls.Single(x => x.Method == "SetAsync")
            .Args[0]
            .Should()
            .BeAssignableTo<IReadOnlyDictionary<string, string>>()
            .Which.Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["badge.asset.group.url"] = $"\"{ADDRESS}/badge/%badgedata%.gif\"",
                    ["group.badge.url"] = $"\"{ADDRESS}/badge/%imagerdata%.gif\"",
                }
            );
        status.GetProperty("imager").GetProperty("status").GetString().Should().Be("absent");

        // It changes the client's variables, which is the gamedata's permission.
        _holds = node => node != PermissionNodes.Gamedata.MANAGE;
        (await SendAsync(HttpMethod.Put, $"{PANEL}/imager/address", new { url = ADDRESS }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);

        (await SendAsync(HttpMethod.Post, $"{PANEL}/imager/restart"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict, "none was built");
        Log().Should().Equal(("set imager address", "completed"), ("restart imager", "failed"));
    }

    [Fact]
    public async Task Choosing_the_repository_takes_a_node_of_its_own_and_building_it_does_not()
    {
        const string SECRET = "ghp_a-secret-token";
        await _git.StartAsync(Ct);
        await _server.StartAsync(Ct);
        await _hotel.AddTargetAsync("play", Ct);
        _git.Token = SECRET;
        object input = new
        {
            url = _git.Url,
            branch = ClientGitHost.MAIN,
            token = SECRET,
        };

        _holds = node => node != PermissionNodes.Admin.CLIENT_REPOSITORY;

        foreach (
            var (method, path) in new[]
            {
                (HttpMethod.Put, "repository"),
                (HttpMethod.Delete, "repository"),
                (HttpMethod.Post, "repository/branches"),
            }
        )
            (await SendAsync(method, $"{PANEL}/{path}", input))
                .StatusCode.Should()
                .Be(HttpStatusCode.Forbidden, "{0} {1}", method, path);

        var before = await JsonAsync(await SendAsync(HttpMethod.Get, PANEL));

        before.GetProperty("canManage").GetBoolean().Should().BeTrue();
        before.GetProperty("canChangeRepository").GetBoolean().Should().BeFalse();
        before.GetProperty("repository").ValueKind.Should().Be(JsonValueKind.Null);

        _holds = _ => true;

        var branches = await JsonAsync(
            await SendAsync(HttpMethod.Post, $"{PANEL}/repository/branches", input)
        );

        branches.GetProperty("default").GetString().Should().Be(ClientGitHost.MAIN);

        var answer = await SendAsync(HttpMethod.Put, $"{PANEL}/repository", input);

        (await answer.Content.ReadAsStringAsync(Ct)).Should().NotContain(SECRET);

        var repository = (await JsonAsync(answer)).GetProperty("repository");

        repository.GetProperty("url").GetString().Should().Be(_git.Url);
        repository.GetProperty("branch").GetString().Should().Be(ClientGitHost.MAIN);
        repository.GetProperty("hasToken").GetBoolean().Should().BeTrue();
        repository.GetProperty("headCommit").GetString().Should().Be(_git.Head);

        _holds = node => node != PermissionNodes.Admin.CLIENT_REPOSITORY;

        var commit = (
            await JsonAsync(await SendAsync(HttpMethod.Get, $"{PANEL}/repository/commits"))
        )[0];

        commit.GetProperty("hash").GetString().Should().Be(_git.Head);
        commit.GetProperty("title").GetString().Should().Be("The first client");
        commit
            .GetProperty("committedAt")
            .GetDateTime()
            .Should()
            .BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(5));

        var unknown = new string('a', 40);

        (await SendAsync(HttpMethod.Post, $"{PANEL}/build", new { commit = unknown }))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);

        var started = await JsonAsync(await SendAsync(HttpMethod.Post, $"{PANEL}/build", new { }));

        started
            .GetProperty("job")
            .GetProperty("title")
            .GetString()
            .Should()
            .Be($"Build and deploy {ClientGitHost.MAIN}");
        Log()
            .Should()
            .Equal(
                ("set repository", "completed"),
                ($"build and deploy commit {unknown}", "failed"),
                ("build and deploy", "completed")
            );
    }

    private (string Arguments, string Outcome)[] Log()
    {
        using var db = _hotel.Db.CreateDbContext();

        db.CommandLogs.Where(x => x.Command != "client" || x.Source != "panel").Should().BeEmpty();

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
        var request = new HttpRequestMessage(method, $"http://127.0.0.1:{_port}{path}");

        if (body is not null)
            request.Content = new StringContent(
                JsonSerializer.Serialize(body),
                Encoding.UTF8,
                "application/json"
            );

        request.Headers.TryAddWithoutValidation("Authorization", "Bearer a-session");

        return await _client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
}
