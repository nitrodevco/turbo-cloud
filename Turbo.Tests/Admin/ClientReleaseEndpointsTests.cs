using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Crypto.Configuration;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.ClientReleases;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Networking.Enums;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Settings.Snapshots;
using Turbo.Tests.ClientReleases;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The hotel's client from the panel (<c>/api/admin/client</c>) and from a client build
/// (<c>/api/admin/client-build</c>), over the real service and protocol: what staff may do, that
/// the build token opens the build's routes and nothing else, and what each answers and logs.
/// What a deploy does is in <see cref="ClientReleaseTests"/>, and building from the repository in
/// <see cref="ClientRepositoryTests"/>.
/// </summary>
public sealed class ClientReleaseEndpointsTests : IAsyncDisposable
{
    private const string TOKEN = "a-build-token";
    private const string PANEL = "/api/admin/client";
    private const string BUILD = "/api/admin/client-build";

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
        Configure();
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
    public async Task Staff_set_a_target_up_upload_a_client_and_deploy_it()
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

        var sent = await JsonAsync(await UploadAsync($"{BUILD}/release", TOKEN));

        sent.GetProperty("message").GetString().Should().Contain("Deploy it in the panel");

        var waiting = await JsonAsync(await SendAsync(HttpMethod.Get, PANEL));
        var release = waiting.GetProperty("releases")[0];

        release.GetProperty("build").GetString().Should().Be("one");
        release.GetProperty("source").GetString().Should().Be("build");
        release.GetProperty("live").GetBoolean().Should().BeFalse();
        release.GetProperty("problem").ValueKind.Should().Be(JsonValueKind.Null);

        var id = release.GetProperty("id").GetInt32();
        var started = await JsonAsync(
            await SendAsync(
                HttpMethod.Post,
                $"{PANEL}/deploy",
                new { releaseId = id, shuffle = true }
            )
        );

        started
            .GetProperty("job")
            .GetProperty("title")
            .GetString()
            .Should()
            .Be("Deploy client one");
        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();

        var after = await JsonAsync(await SendAsync(HttpMethod.Get, PANEL));

        after.GetProperty("job").GetProperty("status").GetString().Should().Be("done");
        after.GetProperty("releases")[0].GetProperty("live").GetBoolean().Should().BeTrue();
        after
            .GetProperty("targets")[0]
            .GetProperty("revision")
            .GetString()
            .Should()
            .Be(Protocol.Revision);
        Log()
            .Should()
            .Equal(
                ("add target", "completed", "panel"),
                ("release sent", "completed", "client-build"),
                ($"deploy release {id} and shuffle", "completed", "panel")
            );
    }

    [Fact]
    public async Task What_is_not_there_or_does_not_fit_is_said_and_logged()
    {
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Post, $"{PANEL}/deploy", new { releaseId = 9 }))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Post, $"{PANEL}/deploy", new { }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict);
        (await SendAsync(HttpMethod.Post, $"{PANEL}/targets", new { name = "x", protocol = "smb" }))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
        (await SendAsync(HttpMethod.Post, $"{PANEL}/targets/4/test"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Delete, $"{PANEL}/pending"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict);

        Log()
            .Should()
            .Equal(
                ("deploy release 9", "failed", "panel"),
                ("deploy", "failed", "panel"),
                ("add target", "failed", "panel"),
                ("discard", "failed", "panel")
            );
    }

    [Fact]
    public async Task A_made_build_token_is_shown_once_saved_and_replaces_the_one_before()
    {
        // The settings layer, as far as this needs it: a saved override is what the option reads.
        var saved = new List<(string Path, string Value)>();
        _hotel.Fakes.Handlers["SaveAsync"] = call =>
        {
            saved.Add(((string)call.Args[0]!, (string)call.Args[1]!));
            _hotel.Config.Set(
                new ClientUpdateConfig
                {
                    BuildToken = JsonSerializer.Deserialize<string>((string)call.Args[1]!)!,
                }
            );

            return Task.FromResult<ServerSettingSnapshot>(null!);
        };
        await _server.StartAsync(Ct);

        var made = await JsonAsync(await SendAsync(HttpMethod.Post, $"{PANEL}/build-token"));
        var token = made.GetProperty("token").GetString()!;

        token.Should().MatchRegex("^[0-9a-f]{64}$");
        saved.Should().Equal(("Turbo:ClientUpdate:BuildToken", JsonSerializer.Serialize(token)));
        (await BuildAsync(HttpMethod.Get, "manifest", token))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
        (await BuildAsync(HttpMethod.Get, "manifest", TOKEN))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);

        // It is never read out again: the page only says one is set.
        var page = await SendAsync(HttpMethod.Get, PANEL);
        var body = await page.Content.ReadAsStringAsync(Ct);

        body.Should().NotContain(token);
        JsonDocument
            .Parse(body)
            .RootElement.GetProperty("buildTokenConfigured")
            .GetBoolean()
            .Should()
            .BeTrue();

        var again = await JsonAsync(await SendAsync(HttpMethod.Post, $"{PANEL}/build-token"));

        again.GetProperty("token").GetString().Should().NotBe(token);
        Log()
            .Should()
            .Equal(("build token", "completed", "panel"), ("build token", "completed", "panel"));
    }

    [Fact]
    public async Task Shuffling_stores_ids_the_server_does_not_speak_yet_until_they_are_discarded()
    {
        await Protocol.ReloadAsync(Ct);
        await _server.StartAsync(Ct);
        var spoken = Protocol.Revision;

        var status = await JsonAsync(await SendAsync(HttpMethod.Post, $"{PANEL}/shuffle"));
        var pending = status.GetProperty("pendingRevision").GetString();

        pending.Should().StartWith("TURBO-").And.NotBe(spoken);
        status.GetProperty("revision").GetString().Should().Be(spoken);
        status.GetProperty("activatesAtUtc").ValueKind.Should().Be(JsonValueKind.Null);
        Protocol.Revision.Should().Be(spoken);
        _hotel.Manifests.Slots[PacketManifestSlot.Pending].Revision.Should().Be(pending);
        _hotel.Manifests.Slots[PacketManifestSlot.Current].Revision.Should().Be(spoken);

        var discarded = await JsonAsync(await SendAsync(HttpMethod.Delete, $"{PANEL}/pending"));

        discarded.GetProperty("pendingRevision").ValueKind.Should().Be(JsonValueKind.Null);
        _hotel.Manifests.Slots.Should().NotContainKey(PacketManifestSlot.Pending);
        Log().Should().Equal(("shuffle", "completed", "panel"), ("discard", "completed", "panel"));
    }

    [Fact]
    public async Task Staff_who_may_only_see_settings_see_the_client_and_change_nothing()
    {
        _holds = node => node is PermissionNodes.Admin.PANEL or PermissionNodes.Admin.SETTINGS_VIEW;
        await _server.StartAsync(Ct);

        var status = await JsonAsync(await SendAsync(HttpMethod.Get, PANEL));

        status.GetProperty("canManage").GetBoolean().Should().BeFalse();
        status.GetProperty("buildTokenConfigured").GetBoolean().Should().BeTrue();
        status.GetProperty("hookConfigured").GetBoolean().Should().BeFalse();

        foreach (
            var (method, path) in new[]
            {
                (HttpMethod.Delete, "releases/1"),
                (HttpMethod.Post, "deploy"),
                (HttpMethod.Post, "build"),
                (HttpMethod.Get, "repository/commits"),
                (HttpMethod.Post, "job/cancel"),
                (HttpMethod.Post, "shuffle"),
                (HttpMethod.Post, "activate"),
                (HttpMethod.Delete, "pending"),
                (HttpMethod.Post, "build-token"),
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

        _hotel.Manifests.Slots.Should().NotContainKey(PacketManifestSlot.Pending);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("another-token")]
    [InlineData("a-session")]
    public async Task The_build_routes_refuse_anything_but_the_build_token(string? token)
    {
        await _server.StartAsync(Ct);

        (await BuildAsync(HttpMethod.Get, "manifest", token))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
        (await BuildAsync(HttpMethod.Post, "finished", token, new { revision = Protocol.Revision }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
        (await UploadAsync($"{BUILD}/release", token))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
        (await _hotel.Service.ListReleasesAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_hotel_without_a_build_token_refuses_every_build_even_one_sending_none()
    {
        _hotel.Config.Set(new ClientUpdateConfig());
        await _server.StartAsync(Ct);

        (await BuildAsync(HttpMethod.Get, "manifest", ""))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_build_token_opens_nothing_but_the_build_routes()
    {
        _hotel.Fakes.Handlers["GetSessionAsync"] = _ =>
            Task.FromResult<AdminSessionSnapshot?>(null);
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Post, $"{PANEL}/shuffle", token: TOKEN))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
        (await SendAsync(HttpMethod.Get, PANEL, token: TOKEN))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_build_is_given_the_waiting_ids_and_key_and_the_spoken_ones_when_none_wait()
    {
        _hotel.Crypto.Set(new CryptoConfig { Enabled = true });
        await Protocol.ReloadAsync(Ct);
        await _server.StartAsync(Ct);

        var spoken = await JsonAsync(await BuildAsync(HttpMethod.Get, "manifest", TOKEN));

        spoken.GetProperty("revision").GetString().Should().Be(Protocol.Revision);
        spoken
            .GetProperty("outgoing")
            .GetProperty("ClientHelloComposer")
            .GetInt32()
            .Should()
            .Be(Protocol.Manifest.Outgoing["ClientHelloComposer"]);

        await SendAsync(HttpMethod.Post, $"{PANEL}/shuffle");

        var pending = await JsonAsync(await BuildAsync(HttpMethod.Get, "manifest", TOKEN));
        var waiting = _hotel.Manifests.Slots[PacketManifestSlot.Pending];

        pending.GetProperty("revision").GetString().Should().Be(waiting.Revision);
        pending
            .GetProperty("incoming")
            .GetProperty("PingMessage")
            .GetInt32()
            .Should()
            .Be(waiting.Incoming["PingMessage"]);
        KeyOf(pending).Should().MatchRegex("^[0-9a-f]+$").And.NotBe(KeyOf(spoken));

        _hotel.Crypto.Set(new CryptoConfig());

        (await JsonAsync(await BuildAsync(HttpMethod.Get, "manifest", TOKEN)))
            .GetProperty("encryption")
            .ValueKind.Should()
            .Be(JsonValueKind.Null, "a hotel with encryption off gives no key");

        static string? KeyOf(JsonElement manifest) =>
            manifest.GetProperty("encryption").GetProperty("modulus").GetString();
    }

    [Fact]
    public async Task A_finished_build_has_everyone_warned_then_the_new_ids_spoken_and_every_connection_closed()
    {
        Configure(notice: 1);
        await _server.StartAsync(Ct);
        await SendAsync(HttpMethod.Post, $"{PANEL}/shuffle");
        var pending = _hotel.Manifests.Slots[PacketManifestSlot.Pending];

        var answer = await JsonAsync(
            await BuildAsync(
                HttpMethod.Post,
                "finished",
                TOKEN,
                new { revision = pending.Revision }
            )
        );

        answer.GetProperty("activating").GetBoolean().Should().BeTrue();
        answer.GetProperty("reloadNoticeSeconds").GetInt32().Should().Be(1);
        Protocol.Revision.Should().NotBe(pending.Revision, "players are warned first");

        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();

        _hotel
            .Fakes.SentToPlayer<HabboBroadcastMessageComposer>(ClientReleaseHotel.PLAYER)
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .Contain("1 seconds");
        Protocol.Revision.Should().Be(pending.Revision);
        _hotel.Manifests.Slots.Should().NotContainKey(PacketManifestSlot.Pending);
        Protocol
            .Parsers.Should()
            .ContainKey(pending.Outgoing["PongComposer"], "the server reads the new ids");
        _hotel.SessionCalls.Should().Equal("SendComposerAsync", "CloseSessionAsync");
        _hotel
            .Fakes.Log.Calls.Single(x => x.Key is "open" && x.Method == "SendComposerAsync")
            .Args[0]
            .Should()
            .BeEquivalentTo(
                new DisconnectReasonEventMessageComposer
                {
                    Reason = DisconnectReasonEventMessageComposer.IncompatibleClientVersion,
                }
            );
        Log()
            .Should()
            .Equal(
                ("shuffle", "completed", "panel"),
                ("build finished", "completed", "client-build")
            );
    }

    [Fact]
    public async Task A_build_made_with_other_ids_than_the_pending_ones_brings_nothing_into_use()
    {
        await _server.StartAsync(Ct);
        await SendAsync(HttpMethod.Post, $"{PANEL}/shuffle");
        var spoken = Protocol.Revision;

        var response = await BuildAsync(
            HttpMethod.Post,
            "finished",
            TOKEN,
            new { revision = "TURBO-0000000000000000" }
        );

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        Protocol.Revision.Should().Be(spoken);
        _hotel.Manifests.Slots.Should().ContainKey(PacketManifestSlot.Pending);
        _hotel.SessionCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_build_of_the_ids_already_spoken_changes_nothing_and_is_not_an_error()
    {
        await _server.StartAsync(Ct);

        var answer = await JsonAsync(
            await BuildAsync(
                HttpMethod.Post,
                "finished",
                TOKEN,
                new { revision = Protocol.Revision }
            )
        );

        answer.GetProperty("activating").GetBoolean().Should().BeFalse();
        _hotel.SessionCalls.Should().BeEmpty();
        Log().Should().BeEmpty();
    }

    [Fact]
    public async Task Staff_can_bring_the_pending_ids_into_use_themselves_and_only_when_some_wait()
    {
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Post, $"{PANEL}/activate"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict);

        await SendAsync(HttpMethod.Post, $"{PANEL}/shuffle");
        var pending = _hotel.Manifests.Slots[PacketManifestSlot.Pending].Revision;

        (await SendAsync(HttpMethod.Post, $"{PANEL}/activate"))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();

        Protocol.Revision.Should().Be(pending);
        _hotel.SessionCalls.Should().Contain("CloseSessionAsync");
        _hotel
            .Fakes.SentToPlayer<HabboBroadcastMessageComposer>(ClientReleaseHotel.PLAYER)
            .Should()
            .BeEmpty("with no wait there is nothing to warn of");
        Log()
            .Select(x => (x.Arguments, x.Outcome))
            .Should()
            .Equal(("activate", "failed"), ("shuffle", "completed"), ("activate", "completed"));
    }

    [Fact]
    public async Task A_release_a_build_sends_is_kept_and_its_log_is_told_what_became_of_it()
    {
        await _server.StartAsync(Ct);

        var sent = await JsonAsync(await UploadAsync($"{BUILD}/release", TOKEN));

        sent.GetProperty("message").GetString().Should().Contain("Deploy it in the panel");
        (await _hotel.Service.ListReleasesAsync(Ct))
            .Should()
            .ContainSingle()
            .Which.Source.Should()
            .Be(Turbo.Primitives.ClientReleases.Enums.ClientReleaseSource.Build);

        var broken = await UploadAsync($"{BUILD}/release", TOKEN, [1, 2, 3]);

        broken.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Log()
            .Should()
            .Equal(
                ("release sent", "completed", "client-build"),
                ("release sent", "failed", "client-build")
            );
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

        var started = await JsonAsync(
            await SendAsync(HttpMethod.Post, $"{PANEL}/build", new { shuffle = true })
        );

        started
            .GetProperty("job")
            .GetProperty("title")
            .GetString()
            .Should()
            .Be($"Build and deploy {ClientGitHost.MAIN}");
        Log()
            .Select(x => (x.Arguments, x.Outcome))
            .Should()
            .Equal(
                ("set repository", "completed"),
                ($"build and deploy commit {unknown}", "failed"),
                ("build and deploy and shuffle", "completed")
            );
    }

    /// <summary>Kestrel refuses a body over 30 MB by itself; a client may be larger, up to the hotel's own limit.</summary>
    [Fact]
    public async Task A_client_may_be_larger_than_other_requests_and_not_than_the_hotel_allows()
    {
        await _server.StartAsync(Ct);
        var files = ClientReleaseHotel.Files("big");
        var filler = new byte[33 * 1024 * 1024];
        Random.Shared.NextBytes(filler);
        files["assets/big.bin"] = Encoding.Latin1.GetString(filler);

        (await UploadAsync($"{BUILD}/release", TOKEN, ClientReleaseHotel.Zip(files)))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);

        var limit = _hotel.Service.UploadMaxBytes;
        var refused = await UploadAsync($"{BUILD}/release", TOKEN, new byte[limit + 2]);

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync(Ct)).Should().Contain("MB");
    }

    private void Configure(int notice = 0) =>
        _hotel.Config.Set(
            new ClientUpdateConfig
            {
                BuildToken = TOKEN,
                ReloadNoticeSeconds = notice,
                PageCheckSeconds = 0,
            }
        );

    private (string Arguments, string Outcome, string Source)[] Log()
    {
        using var db = _hotel.Db.CreateDbContext();

        db.CommandLogs.Where(x => x.Command != "client").Should().BeEmpty();

        return
        [
            .. db
                .CommandLogs.OrderBy(x => x.Id)
                .ToList()
                .Select(x => (x.Arguments, x.Outcome, x.Source ?? string.Empty)),
        ];
    }

    private Task<HttpResponseMessage> BuildAsync(
        HttpMethod method,
        string route,
        string? token,
        object? body = null
    ) => SendAsync(method, $"{BUILD}/{route}", body, token);

    private Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body = null,
        string? token = "a-session"
    ) =>
        SendAsync(
            method,
            path,
            token,
            body is null
                ? null
                : new StringContent(
                    JsonSerializer.Serialize(body),
                    Encoding.UTF8,
                    "application/json"
                )
        );

    private Task<HttpResponseMessage> UploadAsync(string path, string? token, byte[]? zip = null)
    {
        var content = new ByteArrayContent(
            zip ?? ClientReleaseHotel.Zip(ClientReleaseHotel.Files("one"))
        );
        content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");

        return SendAsync(HttpMethod.Post, path, token, content);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? token,
        HttpContent? content
    )
    {
        var request = new HttpRequestMessage(method, $"http://127.0.0.1:{_port}{path}")
        {
            Content = content,
        };

        if (token is not null)
            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");

        return await _client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
}
