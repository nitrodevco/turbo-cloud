using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Admin.Configuration;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Crypto;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Enums;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Settings;
using Turbo.Primitives.Settings.Snapshots;
using Turbo.Protocol;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The hotel's packet ids from the panel (<c>/api/admin/client-update</c>) and from a client build
/// (<c>/api/admin/client-build</c>), over the real protocol and an in-memory manifest store: rotating
/// stores ids the server does not speak yet, a build reads them with the build token and nothing
/// else does, and a finished build (or staff) has everyone warned, the new ids spoken and every
/// connection closed with the reason a client reloads on.
/// </summary>
public sealed class ClientUpdateEndpointsTests : IAsyncDisposable
{
    private const string TOKEN = "a-build-token";
    private const int PLAYER = 20;

    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly HttpClient _client = new();
    private readonly MemoryPacketManifestStore _store = new();
    private readonly TestOptionsMonitor<ClientUpdateConfig> _config = new(
        new ClientUpdateConfig { BuildToken = TOKEN, ReloadNoticeSeconds = 1 }
    );
    private readonly IPacketProtocol _protocol;
    private readonly ISessionContext _session;
    private readonly int _port;
    private readonly IHostedService _server;

    /// <summary>The nodes the staff member holds.</summary>
    private Func<string, bool> _holds = _ => true;

    public ClientUpdateEndpointsTests()
    {
        _port = TestPorts.Free();
        _protocol = PacketHarness.NewProtocol(_store);
        _session = _fakes.Create<ISessionContext>("open");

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
        _fakes.Handlers["GetOnlinePlayerIds"] = _ =>
            (IReadOnlyCollection<PlayerId>)new List<PlayerId> { new(PLAYER) };
        _fakes.Handlers["GetSessions"] = _ =>
            (IReadOnlyCollection<ISessionContext>)new List<ISessionContext> { _session };
        _fakes.Handlers["GetTextAsync"] = _ => Task.FromResult<string?>(null);

        (_server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{_port}",
            _fakes,
            NullLoggerFactory.Instance,
            configure: services =>
            {
                services.AddSingleton(_protocol);
                services.AddSingleton<IOptionsMonitor<ClientUpdateConfig>>(_config);
            }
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
    public async Task A_made_build_token_is_shown_once_saved_and_replaces_the_one_before()
    {
        // The settings layer, as far as this needs it: a saved override is what the option reads.
        var saved = new List<(string Path, string Value)>();
        _fakes.Handlers["SaveAsync"] = call =>
        {
            saved.Add(((string)call.Args[0]!, (string)call.Args[1]!));
            _config.Set(
                new ClientUpdateConfig
                {
                    BuildToken = JsonSerializer.Deserialize<string>((string)call.Args[1]!)!,
                }
            );

            return Task.FromResult<ServerSettingSnapshot>(null!);
        };
        await _server.StartAsync(Ct);

        var made = await JsonAsync(
            await SendAsync(HttpMethod.Post, "/api/admin/client-update/build-token")
        );
        var token = made.GetProperty("token").GetString()!;

        token.Should().MatchRegex("^[0-9a-f]{64}$");
        saved.Should().Equal(("Turbo:ClientUpdate:BuildToken", JsonSerializer.Serialize(token)));
        (await BuildAsync(HttpMethod.Get, "/api/admin/client-build/manifest", token))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
        (await BuildAsync(HttpMethod.Get, "/api/admin/client-build/manifest", TOKEN))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);

        // It is never read out again: the status only says one is set.
        var status = await SendAsync(HttpMethod.Get, "/api/admin/client-update");
        var body = await status.Content.ReadAsStringAsync(Ct);

        body.Should().NotContain(token);
        JsonDocument
            .Parse(body)
            .RootElement.GetProperty("buildTokenConfigured")
            .GetBoolean()
            .Should()
            .BeTrue();

        var again = await JsonAsync(
            await SendAsync(HttpMethod.Post, "/api/admin/client-update/build-token")
        );

        again.GetProperty("token").GetString().Should().NotBe(token);
        Log()
            .Should()
            .Equal(("build token", "completed", "panel"), ("build token", "completed", "panel"));
    }

    [Fact]
    public async Task Rotating_stores_ids_the_server_does_not_speak_yet()
    {
        await _protocol.ReloadAsync(Ct);
        await _server.StartAsync(Ct);
        var spoken = _protocol.Revision;

        var status = await JsonAsync(
            await SendAsync(HttpMethod.Post, "/api/admin/client-update/rotate")
        );

        var pending = status.GetProperty("pendingRevision").GetString();

        pending.Should().StartWith("TURBO-").And.NotBe(spoken);
        status.GetProperty("revision").GetString().Should().Be(spoken);
        status.GetProperty("activatesAtUtc").ValueKind.Should().Be(JsonValueKind.Null);
        _protocol.Revision.Should().Be(spoken);
        _store.Slots[PacketManifestSlot.Pending].Revision.Should().Be(pending);
        _store.Slots[PacketManifestSlot.Current].Revision.Should().Be(spoken);
        Log().Should().Equal(("rotate", "completed", "panel"));
    }

    [Fact]
    public async Task A_rotation_moves_every_packet_but_the_hello_and_the_disconnect_reason()
    {
        await _server.StartAsync(Ct);
        var before = _protocol.Manifest;

        await SendAsync(HttpMethod.Post, "/api/admin/client-update/rotate");

        var pending = _store.Slots[PacketManifestSlot.Pending];

        pending.Outgoing.Keys.Should().BeEquivalentTo(before.Outgoing.Keys);
        pending.Incoming.Keys.Should().BeEquivalentTo(before.Incoming.Keys);
        pending.Outgoing["ClientHelloComposer"].Should().Be(before.Outgoing["ClientHelloComposer"]);
        pending
            .Incoming["DisconnectReasonMessage"]
            .Should()
            .Be(before.Incoming["DisconnectReasonMessage"]);
        pending.Incoming.Values.Should().OnlyHaveUniqueItems();
        pending.Outgoing.Values.Should().OnlyHaveUniqueItems();
        pending
            .Incoming.Values.Concat(pending.Outgoing.Values)
            .Should()
            .OnlyContain(x => x >= 0 && x < 20000);
        pending
            .Incoming.Count(x => before.Incoming[x.Key] == x.Value)
            .Should()
            .BeLessThan(pending.Incoming.Count / 10, "the ids are drawn again, not kept");
    }

    [Fact]
    public async Task Staff_who_may_only_see_settings_see_the_ids_and_change_nothing()
    {
        _holds = node => node is PermissionNodes.Admin.PANEL or PermissionNodes.Admin.SETTINGS_VIEW;
        await _server.StartAsync(Ct);

        var status = await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/client-update"));

        status.GetProperty("canManage").GetBoolean().Should().BeFalse();
        status.GetProperty("buildTokenConfigured").GetBoolean().Should().BeTrue();
        status.GetProperty("deployConfigured").GetBoolean().Should().BeFalse();

        foreach (
            var (method, path) in new[]
            {
                (HttpMethod.Post, "/api/admin/client-update/rotate"),
                (HttpMethod.Post, "/api/admin/client-update/deploy"),
                (HttpMethod.Post, "/api/admin/client-update/activate"),
                (HttpMethod.Delete, "/api/admin/client-update/pending"),
                (HttpMethod.Post, "/api/admin/client-update/build-token"),
            }
        )
            (await SendAsync(method, path)).StatusCode.Should().Be(HttpStatusCode.Forbidden, path);

        _store.Slots.Should().NotContainKey(PacketManifestSlot.Pending);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("another-token")]
    [InlineData("a-session")]
    public async Task The_build_routes_refuse_anything_but_the_build_token(string? token)
    {
        await _server.StartAsync(Ct);

        (await BuildAsync(HttpMethod.Get, "/api/admin/client-build/manifest", token))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
        (
            await BuildAsync(
                HttpMethod.Post,
                "/api/admin/client-build/finished",
                token,
                new { revision = _protocol.Revision }
            )
        )
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_hotel_without_a_build_token_refuses_every_build_even_one_sending_none()
    {
        _config.Set(new ClientUpdateConfig());
        await _server.StartAsync(Ct);

        (await BuildAsync(HttpMethod.Get, "/api/admin/client-build/manifest", ""))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_build_token_opens_nothing_but_the_build_routes()
    {
        _fakes.Handlers["GetSessionAsync"] = _ => Task.FromResult<AdminSessionSnapshot?>(null);
        await _server.StartAsync(Ct);

        (await BuildAsync(HttpMethod.Post, "/api/admin/client-update/rotate", TOKEN))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
        (await BuildAsync(HttpMethod.Get, "/api/admin/client-update", TOKEN))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_build_is_given_the_pending_ids_and_the_spoken_ones_when_none_wait()
    {
        await _server.StartAsync(Ct);

        var spoken = await JsonAsync(
            await BuildAsync(HttpMethod.Get, "/api/admin/client-build/manifest", TOKEN)
        );

        spoken.GetProperty("revision").GetString().Should().Be(_protocol.Revision);
        spoken
            .GetProperty("outgoing")
            .GetProperty("ClientHelloComposer")
            .GetInt32()
            .Should()
            .Be(_protocol.Manifest.Outgoing["ClientHelloComposer"]);

        await SendAsync(HttpMethod.Post, "/api/admin/client-update/rotate");

        var pending = await JsonAsync(
            await BuildAsync(HttpMethod.Get, "/api/admin/client-build/manifest", TOKEN)
        );

        pending
            .GetProperty("revision")
            .GetString()
            .Should()
            .Be(_store.Slots[PacketManifestSlot.Pending].Revision);
        pending
            .GetProperty("incoming")
            .GetProperty("PingMessage")
            .GetInt32()
            .Should()
            .Be(_store.Slots[PacketManifestSlot.Pending].Incoming["PingMessage"]);
    }

    [Fact]
    public async Task A_build_is_given_the_hotels_public_key_while_encryption_is_on()
    {
        RsaPublicKey? key = null;
        _fakes.Handlers["GetClientKeyAsync"] = _ => Task.FromResult(key);
        await _server.StartAsync(Ct);

        var plain = await JsonAsync(
            await BuildAsync(HttpMethod.Get, "/api/admin/client-build/manifest", TOKEN)
        );

        plain.GetProperty("encryption").ValueKind.Should().Be(JsonValueKind.Null);

        key = new RsaPublicKey("c0ffee", "10001");

        // Neither a stranger's request nor the ids that wait have a say in it.
        (await BuildAsync(HttpMethod.Get, "/api/admin/client-build/manifest", "another-token"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
        await SendAsync(HttpMethod.Post, "/api/admin/client-update/rotate");

        var encrypted = await JsonAsync(
            await BuildAsync(HttpMethod.Get, "/api/admin/client-build/manifest", TOKEN)
        );

        encrypted
            .GetProperty("revision")
            .GetString()
            .Should()
            .Be(_store.Slots[PacketManifestSlot.Pending].Revision);
        encrypted
            .GetProperty("encryption")
            .GetRawText()
            .Should()
            .Be("""{"modulus":"c0ffee","exponent":"10001"}""");
        _fakes.Log.Of("GetClientKeyAsync").Should().HaveCount(2, "a refused build makes no key");
    }

    [Fact]
    public async Task A_finished_build_has_everyone_warned_then_the_new_ids_spoken_and_every_connection_closed()
    {
        await _server.StartAsync(Ct);
        await SendAsync(HttpMethod.Post, "/api/admin/client-update/rotate");
        var pending = _store.Slots[PacketManifestSlot.Pending];

        var answer = await JsonAsync(
            await BuildAsync(
                HttpMethod.Post,
                "/api/admin/client-build/finished",
                TOKEN,
                new { revision = pending.Revision }
            )
        );

        answer.GetProperty("activating").GetBoolean().Should().BeTrue();
        answer.GetProperty("reloadNoticeSeconds").GetInt32().Should().Be(1);
        _protocol.Revision.Should().NotBe(pending.Revision, "players are warned first");

        var status = await JsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/client-update"));

        status.GetProperty("activatesAtUtc").ValueKind.Should().Be(JsonValueKind.String);

        await Eventually(() => _protocol.Revision == pending.Revision);

        _fakes
            .SentToPlayer<HabboBroadcastMessageComposer>(PLAYER)
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .Contain("1 seconds");
        _store.Slots.Should().NotContainKey(PacketManifestSlot.Pending);
        _store.Slots[PacketManifestSlot.Current].Revision.Should().Be(pending.Revision);
        _protocol
            .Parsers.Should()
            .ContainKey(pending.Outgoing["PongComposer"], "the server reads the new ids");

        await Eventually(() => SessionCalls().Contains("CloseSessionAsync"));

        SessionCalls().Should().Equal("SendComposerAsync", "CloseSessionAsync");
        _fakes
            .Log.Calls.Single(x => x.Key is "open" && x.Method == "SendComposerAsync")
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
                ("rotate", "completed", "panel"),
                ("build finished", "completed", "client-build")
            );
    }

    [Fact]
    public async Task A_build_made_with_other_ids_than_the_pending_ones_brings_nothing_into_use()
    {
        await _server.StartAsync(Ct);
        await SendAsync(HttpMethod.Post, "/api/admin/client-update/rotate");
        var spoken = _protocol.Revision;

        var response = await BuildAsync(
            HttpMethod.Post,
            "/api/admin/client-build/finished",
            TOKEN,
            new { revision = "TURBO-0000000000000000" }
        );

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        _protocol.Revision.Should().Be(spoken);
        _store.Slots.Should().ContainKey(PacketManifestSlot.Pending);
        SessionCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_build_of_the_ids_already_spoken_changes_nothing_and_is_not_an_error()
    {
        await _server.StartAsync(Ct);

        var answer = await JsonAsync(
            await BuildAsync(
                HttpMethod.Post,
                "/api/admin/client-build/finished",
                TOKEN,
                new { revision = _protocol.Revision }
            )
        );

        answer.GetProperty("activating").GetBoolean().Should().BeFalse();
        SessionCalls().Should().BeEmpty();
        Log().Should().BeEmpty();
    }

    [Fact]
    public async Task Staff_can_bring_the_pending_ids_into_use_themselves_and_only_when_some_wait()
    {
        _config.Set(new ClientUpdateConfig { BuildToken = TOKEN, ReloadNoticeSeconds = 0 });
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Post, "/api/admin/client-update/activate"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict);

        await SendAsync(HttpMethod.Post, "/api/admin/client-update/rotate");
        var pending = _store.Slots[PacketManifestSlot.Pending].Revision;

        (await SendAsync(HttpMethod.Post, "/api/admin/client-update/activate"))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);

        await Eventually(() => _protocol.Revision == pending);
        await Eventually(() => SessionCalls().Contains("CloseSessionAsync"));

        _fakes
            .SentToPlayer<HabboBroadcastMessageComposer>(PLAYER)
            .Should()
            .BeEmpty("with no wait there is nothing to warn of");
        Log()
            .Select(x => (x.Arguments, x.Outcome))
            .Should()
            .Equal(("activate", "failed"), ("rotate", "completed"), ("activate", "completed"));
    }

    [Fact]
    public async Task Discarding_calls_the_countdown_off_and_the_server_keeps_its_ids()
    {
        _config.Set(new ClientUpdateConfig { BuildToken = TOKEN, ReloadNoticeSeconds = 600 });
        await _server.StartAsync(Ct);
        await SendAsync(HttpMethod.Post, "/api/admin/client-update/rotate");
        var spoken = _protocol.Revision;

        await SendAsync(HttpMethod.Post, "/api/admin/client-update/activate");

        (await SendAsync(HttpMethod.Post, "/api/admin/client-update/rotate"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict, "the ids a countdown runs to do not change under it");

        var status = await JsonAsync(
            await SendAsync(HttpMethod.Delete, "/api/admin/client-update/pending")
        );

        status.GetProperty("pendingRevision").ValueKind.Should().Be(JsonValueKind.Null);
        status.GetProperty("activatesAtUtc").ValueKind.Should().Be(JsonValueKind.Null);
        _protocol.Revision.Should().Be(spoken);
        _store.Slots.Should().NotContainKey(PacketManifestSlot.Pending);
        SessionCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_deploy_without_an_address_is_refused_and_logged()
    {
        await _server.StartAsync(Ct);

        (await SendAsync(HttpMethod.Post, "/api/admin/client-update/deploy"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Conflict);

        Log().Should().Equal(("deploy", "failed", "panel"));
    }

    private string[] SessionCalls() =>
        [.. _fakes.Log.Calls.Where(x => x.Key is "open").Select(x => x.Method)];

    private static async Task Eventually(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        while (!condition())
            await Task.Delay(20, timeout.Token);
    }

    private (string Arguments, string Outcome, string Source)[] Log()
    {
        using var db = _db.CreateDbContext();

        db.CommandLogs.Where(x => x.Command != "client").Should().BeEmpty();

        return
        [
            .. db
                .CommandLogs.OrderBy(x => x.Id)
                .ToList()
                .Select(x => (x.Arguments, x.Outcome, x.Source ?? string.Empty)),
        ];
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path) =>
        BuildAsync(method, path, "a-session");

    private async Task<HttpResponseMessage> BuildAsync(
        HttpMethod method,
        string path,
        string? token,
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

        if (token is not null)
            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");

        return await _client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
}
