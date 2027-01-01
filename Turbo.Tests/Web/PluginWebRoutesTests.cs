using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Authentication;
using Turbo.Contracts.Plugins.Web;
using Turbo.Database.Context;
using Turbo.Database.Entities.Players;
using Turbo.Players.Accounts;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Primitives.Authentication;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Web;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Support;
using Turbo.Web.Accounts;
using Turbo.Web.Configuration;
using Turbo.Web.Discord;
using Turbo.Web.Plugins;
using Turbo.Web.Sessions;
using Xunit;

namespace Turbo.Tests.Web;

/// <summary>
/// Plugins' player-facing web routes (<c>docs/plugin-web-routes.md</c>) over real HTTP on the public
/// web host: a compiled plugin's routes are found as it loads, answer anonymous callers and signed-in
/// players (the client's token or the site's cookie) as each route says, honour
/// <c>[RequiresPermission]</c>, the body, time and rate caps and the hotel's sites (CORS), refuse
/// patterns outside the plugin's prefix at load, and answer 404 once the plugin unloads.
/// </summary>
public sealed class PluginWebRoutesTests : IAsyncDisposable
{
    private const string SITE = "https://example.com";
    private const string CLIENT = "https://play.example.com";
    private const int PLAYER = 7;

    private const string BOARD = """
        using System;
        using System.Collections.Concurrent;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.Extensions.DependencyInjection;
        using Turbo.Contracts.Plugins;
        using Turbo.Contracts.Plugins.Exports;
        using Turbo.Contracts.Plugins.Web;
        using Turbo.Primitives.Players.Permissions;

        namespace Board;

        public sealed class BoardPlugin : ITurboPlugin
        {
            public string Key => "board";
            public string Version => "1.0.0";
            public void ConfigureServices(IServiceCollection services, PluginManifest manifest) =>
                services.AddSingleton<Notes>();
            public Task StartAsync(IServiceProvider services, CancellationToken ct) => Task.CompletedTask;
            public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
            public Task BindExportsAsync(IExportBinder binder, IServiceProvider services) => Task.CompletedTask;
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        public sealed class Notes
        {
            public ConcurrentDictionary<string, string> ByName { get; } = new();
        }

        public sealed class ListRoute(Notes notes) : IPluginWebRoute
        {
            public string Method => "GET";
            public string Pattern => "notes";
            public bool Anonymous => true;
            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(PluginWebResult.Ok(new { count = notes.ByName.Count, player = request.PlayerId }));
        }

        public sealed class SaveRoute(Notes notes) : IPluginWebRoute
        {
            public string Method => "POST";
            public string Pattern => "notes/{name}";
            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct)
            {
                var text = request.Body?.GetProperty("text").GetString() ?? "";
                notes.ByName[request.Route["name"]] = text;
                return Task.FromResult(PluginWebResult.Ok(new { player = request.PlayerId, name = request.Route["name"], text }));
            }
        }

        [RequiresPermission("plugin.board.moderate")]
        public sealed class ClearRoute(Notes notes) : IPluginWebRoute
        {
            public string Method => "DELETE";
            public string Pattern => "notes";
            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct)
            {
                notes.ByName.Clear();
                return Task.FromResult(PluginWebResult.NoContent());
            }
        }

        public sealed class SlowRoute : IPluginWebRoute
        {
            public string Method => "GET";
            public string Pattern => "slow";
            public bool Anonymous => true;
            public async Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct)
            {
                await Task.Delay(TimeSpan.FromMinutes(1), CancellationToken.None);
                return PluginWebResult.NoContent();
            }
        }

        // A webhook: the sender signs the body's bytes and says so in a header.
        public sealed class HookRoute : IPluginWebRoute
        {
            public string Method => "POST";
            public string Pattern => "hook";
            public bool Anonymous => true;
            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(Hooks.Answer(request));
        }

        public sealed class CredentialHookRoute : IPluginWebRoute
        {
            public string Method => "POST";
            public string Pattern => "hook/credentials";
            public bool Anonymous => true;
            public bool CredentialHeaders => true;
            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(Hooks.Answer(request));
        }

        public static class Hooks
        {
            public static PluginWebResult Answer(PluginWebRequest request)
            {
                var expected = Convert.ToHexString(
                    System.Security.Cryptography.HMACSHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes("hook-secret"),
                        request.RawBody.Span
                    )
                );
                var sent = request.Headers.TryGetValue("X-Hook-Signature", out var signature)
                    ? signature
                    : "";

                if (!string.Equals(expected, sent, StringComparison.OrdinalIgnoreCase))
                    return PluginWebResult.Forbidden("Bad signature.");

                return PluginWebResult.Ok(new
                {
                    eventType = request.Body?.GetProperty("event").GetString(),
                    names = string.Join(",", request.Headers.Keys),
                    cookie = request.Headers.ContainsKey("cookie"),
                    authorization = request.Headers.ContainsKey("Authorization"),
                });
            }
        }

        // A notification taken with nothing to answer (an MCP server's notifications).
        public sealed class SeenRoute : IPluginWebRoute
        {
            public string Method => "POST";
            public string Pattern => "seen";
            public bool Anonymous => true;
            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(PluginWebResult.Accepted());
        }

        public sealed class BrokenRoute : IPluginWebRoute
        {
            public string Method => "GET";
            public string Pattern => "broken";
            public bool Anonymous => true;
            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                throw new InvalidOperationException("secret detail");
        }
        """;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly PluginWebRoutes _routes = new();
    private readonly CapturingLogger<PluginWebEndpoints> _log = new();
    private readonly CapturingLogger<PluginManager> _managerLog = new();
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-web-routes-" + Guid.NewGuid().ToString("N")
    );
    private readonly int _port = TestPorts.Free();
    private readonly HashSet<string> _held = [];
    private PluginManager? _manager;
    private IHostedService? _server;
    private PlayerWebTokens? _tokens;
    private WebSessions? _sessions;
    private HttpClient? _http;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PluginWebRoutesTests()
    {
        _fakes.Handlers["HasAsync"] = call =>
            Task.FromResult(_held.Contains((string)call.Args[0]!));
        _db.Insert(
            new PlayerEntity
            {
                Id = PLAYER,
                Name = "bob",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
    }

    public async ValueTask DisposeAsync()
    {
        _http?.Dispose();

        if (_server is { } server)
        {
            await server.StopAsync(CancellationToken.None);
            await ((IAsyncDisposable)server).DisposeAsync();
        }

        if (_manager is { } manager)
            await manager.UnloadAllAsync(CancellationToken.None);

        _db.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task An_anonymous_route_answers_anyone_and_a_player_route_only_a_signed_in_player()
    {
        await StartAsync();

        var anonymous = await SendAsync(HttpMethod.Get, "notes");

        anonymous.Status.Should().Be(200);
        anonymous.Json.GetProperty("player").ValueKind.Should().Be(JsonValueKind.Null);

        (await SendAsync(HttpMethod.Post, "notes/today", new { text = "hi" }))
            .Status.Should()
            .Be(401, "a route is for players unless it says it is anonymous");

        var token = _tokens!.Issue(PLAYER)!;
        var saved = await SendAsync(
            HttpMethod.Post,
            "notes/today",
            new { text = "hi" },
            token.Token
        );

        saved.Status.Should().Be(200);
        saved.Json.GetProperty("player").GetInt32().Should().Be(PLAYER);
        saved.Json.GetProperty("name").GetString().Should().Be("today");
        saved.Json.GetProperty("text").GetString().Should().Be("hi");

        // The anonymous route knows the player when one is signed in.
        (await SendAsync(HttpMethod.Get, "notes", bearer: token.Token))
            .Json.GetProperty("player")
            .GetInt32()
            .Should()
            .Be(PLAYER);
        token
            .BaseUrl.Should()
            .Be(SITE, "with no address of their own the routes are the site's /api");
    }

    [Fact]
    public async Task An_accepted_answer_is_202_with_no_body()
    {
        await StartAsync();

        var seen = await SendAsync(
            HttpMethod.Post,
            "seen",
            new { method = "notifications/initialized" }
        );

        seen.Status.Should().Be(202);
        seen.Json.ValueKind.Should().Be(JsonValueKind.Undefined, "MCP wants no body with a 202");
    }

    [Fact]
    public async Task The_site_session_cookie_signs_a_player_in_and_a_stale_token_is_told_to_sign_in_again()
    {
        await StartAsync();

        var (session, _) = await _sessions!.StartAsync(PLAYER, Ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/plugins/board/notes/x")
        {
            Content = new StringContent(
                "{\"text\":\"from the site\"}",
                Encoding.UTF8,
                "application/json"
            ),
        };

        request.Headers.Add("Cookie", $"turbo_session={session}");

        var response = await _http!.SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var first = _tokens!.Issue(PLAYER)!;

        _tokens.Issue(PLAYER);

        (await SendAsync(HttpMethod.Get, "notes", bearer: first.Token))
            .Status.Should()
            .Be(401, "a new token replaced it, so the client asks for another");
        (await SendAsync(HttpMethod.Get, "notes", bearer: "made-up")).Status.Should().Be(401);
    }

    [Fact]
    public async Task A_route_that_requires_a_permission_answers_only_players_holding_it()
    {
        await StartAsync();

        var token = _tokens!.Issue(PLAYER)!.Token;

        (await SendAsync(HttpMethod.Delete, "notes", bearer: token)).Status.Should().Be(403);

        _held.Add("plugin.board.moderate");

        (await SendAsync(HttpMethod.Delete, "notes", bearer: token)).Status.Should().Be(204);
        (await SendAsync(HttpMethod.Delete, "notes")).Status.Should().Be(401);
    }

    [Fact]
    public async Task The_body_time_and_failures_are_capped_and_kept_from_the_caller()
    {
        await StartAsync(new PluginRoutesConfig { MaxBodyBytes = 64, TimeoutSeconds = 1 });

        var token = _tokens!.Issue(PLAYER)!.Token;

        (await SendAsync(HttpMethod.Post, "notes/x", new { text = new string('a', 100) }, token))
            .Status.Should()
            .Be(413);
        (await SendRawAsync(HttpMethod.Post, "notes/x", "not json", token)).Status.Should().Be(400);
        (await SendAsync(HttpMethod.Get, "slow")).Status.Should().Be(504);

        var broken = await SendAsync(HttpMethod.Get, "broken");

        broken.Status.Should().Be(500);
        broken.Json.GetProperty("error").GetString().Should().NotContain("secret");
        _log.AtLeast(LogLevel.Error).Should().Contain(x => x.Message.Contains("board"));
    }

    [Fact]
    public async Task A_webhook_route_is_handed_the_headers_and_the_body_as_sent_without_the_callers_credentials()
    {
        await StartAsync();

        var token = _tokens!.Issue(PLAYER)!.Token;
        // Spacing JSON would lose: a signature over the parsed body would not match.
        const string BODY = "{ \"event\" :  \"PAYMENT.CAPTURE.COMPLETED\" }";
        var signature = Convert.ToHexString(
            System.Security.Cryptography.HMACSHA256.HashData(
                Encoding.UTF8.GetBytes("hook-secret"),
                Encoding.UTF8.GetBytes(BODY)
            )
        );
        var headers = new Dictionary<string, string>
        {
            ["X-Hook-Signature"] = signature,
            ["Cookie"] = "turbo_session=abc",
        };

        var hook = await SendRawAsync(HttpMethod.Post, "hook", BODY, token, headers: headers);

        hook.Status.Should().Be(200);
        hook.Json.GetProperty("eventType").GetString().Should().Be("PAYMENT.CAPTURE.COMPLETED");
        hook.Json.GetProperty("names").GetString().Should().Contain("x-hook-signature");
        hook.Json.GetProperty("cookie").GetBoolean().Should().BeFalse();
        hook.Json.GetProperty("authorization").GetBoolean().Should().BeFalse();

        var forged = await SendRawAsync(
            HttpMethod.Post,
            "hook",
            BODY.Replace("CAPTURE", "REFUND"),
            token,
            headers: headers
        );

        forged.Status.Should().Be(403);

        var credentials = await SendRawAsync(
            HttpMethod.Post,
            "hook/credentials",
            BODY,
            token,
            headers: headers
        );

        credentials.Status.Should().Be(200);
        credentials.Json.GetProperty("cookie").GetBoolean().Should().BeTrue();
        credentials.Json.GetProperty("authorization").GetBoolean().Should().BeTrue();

        // The provider's own bearer token, not a player's: answered 401 before (fwgaps 10-25).
        var providers = await SendRawAsync(
            HttpMethod.Post,
            "hook/credentials",
            BODY,
            "the-providers-own-token",
            headers: headers
        );

        providers.Status.Should().Be(200);
        providers.Json.GetProperty("authorization").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task A_player_and_an_address_are_limited_per_minute()
    {
        await StartAsync(
            new PluginRoutesConfig
            {
                RequestsPerMinutePerPlayer = 2,
                RequestsPerMinutePerAddress = 4,
            }
        );

        var token = _tokens!.Issue(PLAYER)!.Token;

        (await SendAsync(HttpMethod.Get, "notes", bearer: token)).Status.Should().Be(200);
        (await SendAsync(HttpMethod.Get, "notes", bearer: token)).Status.Should().Be(200);

        var limited = await SendAsync(HttpMethod.Get, "notes", bearer: token);

        limited.Status.Should().Be(429);
        limited.RetryAfter.Should().NotBeNull();
        (await SendAsync(HttpMethod.Get, "notes"))
            .Status.Should()
            .Be(200, "anonymous calls count against the address only");
        (await SendAsync(HttpMethod.Get, "notes"))
            .Status.Should()
            .Be(429, "the address's fifth call");
    }

    [Fact]
    public async Task The_hotels_own_sites_may_call_from_a_browser_and_others_may_not_change_anything()
    {
        await StartAsync();

        using var preflight = new HttpRequestMessage(
            HttpMethod.Options,
            "/api/plugins/board/notes/x"
        );

        preflight.Headers.Add("Origin", CLIENT);
        preflight.Headers.Add("Access-Control-Request-Method", "POST");

        var answer = await _http!.SendAsync(preflight, Ct);

        answer.StatusCode.Should().Be(HttpStatusCode.NoContent);
        answer.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(CLIENT);
        answer.Headers.GetValues("Access-Control-Allow-Methods").Single().Should().Contain("POST");
        answer
            .Headers.GetValues("Access-Control-Allow-Headers")
            .Single()
            .Should()
            .Contain("Authorization");

        var token = _tokens!.Issue(PLAYER)!.Token;

        (await SendAsync(HttpMethod.Post, "notes/x", new { text = "a" }, token, origin: CLIENT))
            .Status.Should()
            .Be(200);
        (
            await SendAsync(
                HttpMethod.Post,
                "notes/x",
                new { text = "a" },
                token,
                origin: "https://elsewhere.test"
            )
        )
            .Status.Should()
            .Be(403);
    }

    [Fact]
    public async Task A_route_is_gone_the_moment_its_plugin_unloads_and_unknown_ones_are_not_found()
    {
        await StartAsync();

        (await SendAsync(HttpMethod.Get, "notes")).Status.Should().Be(200);
        (await SendAsync(HttpMethod.Get, "nothing")).Status.Should().Be(404);
        (await SendRawAsync(HttpMethod.Get, "notes", null, null, key: "missing"))
            .Status.Should()
            .Be(404);

        await _manager!.UnloadAllAsync(Ct);

        (await SendAsync(HttpMethod.Get, "notes")).Status.Should().Be(404);
    }

    [Fact]
    public async Task A_signed_in_client_is_given_a_token_over_its_socket_that_calls_as_its_player()
    {
        await StartAsync();

        var harness = new PacketHarness();

        harness.Resolver.Overrides[typeof(IPlayerWebTokens)] = _tokens!;

        var reply = (
            await harness.SendAsync(
                PacketHarness.Incoming("TurboWebSessionRequestMessageEvent"),
                [],
                playerId: PLAYER
            )
        ).Single();

        reply.Header.Should().Be(PacketHarness.Outgoing("TurboWebSessionMessageComposer"));

        var baseUrl = reply.PopString();
        var token = reply.PopString();

        baseUrl.Should().Be(SITE);
        reply.PopInt().Should().Be(60 * 60);
        (await SendAsync(HttpMethod.Post, "notes/x", new { text = "from the client" }, token))
            .Json.GetProperty("player")
            .GetInt32()
            .Should()
            .Be(PLAYER);
    }

    [Fact]
    public async Task A_plugins_play_policy_is_found_as_it_loads_and_taken_away_as_it_unloads()
    {
        var policies = new PlayPolicies(NullLogger<PlayPolicies>.Instance);
        var source =
            Route("gate", "GET", "x", anonymous: true, attribute: "")
            + """

                public sealed class VoteFirst : Turbo.Primitives.Authentication.IPlayPolicy
                {
                    public System.Threading.Tasks.ValueTask<Turbo.Primitives.Authentication.PlayDecision> CheckAsync(
                        Turbo.Primitives.Authentication.PlayRequest request,
                        System.Threading.CancellationToken ct
                    ) => System.Threading.Tasks.ValueTask.FromResult(
                        Turbo.Primitives.Authentication.PlayDecision.Refuse("Vote first.", "https://vote.example.com/")
                    );
                }
                """;
        var request = new PlayRequest(PLAYER, PlaySource.Site, "127.0.0.1");

        (await policies.CheckAsync(request, Ct))
            .Allowed.Should()
            .BeTrue("with no policy everyone plays");
        (await LoadAsync("gate", source, new PlayPolicyFeatureProcessor(policies)))
            .State.Should()
            .Be(PluginStateType.Loaded);

        var refused = await policies.CheckAsync(request, Ct);

        refused.Allowed.Should().BeFalse();
        refused.RedirectUrl.Should().Be("https://vote.example.com/");

        await _manager!.UnloadAllAsync(Ct);

        (await policies.CheckAsync(request, Ct)).Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task The_running_versions_routes_go_on_answering_when_a_new_one_does_not_compile()
    {
        await StartAsync();
        PluginBuilder.Write(_folder, "board", "public class Broken { int x = ; }");

        var reload = () => _manager!.ReloadAsync("board", Ct);

        await reload.Should().ThrowAsync<Exception>();
        _manager!.Snapshot().Single().State.Should().Be(PluginStateType.Failed);
        (await SendAsync(HttpMethod.Get, "notes")).Status.Should().Be(200);
    }

    [Fact]
    public async Task A_plugin_whose_routes_answered_reloads_and_unloads_without_a_leak()
    {
        // Collections, not time, decide: the suite beside it slows each one down (merge gates
        // 10-24 reported it held after 5 seconds of them).
        _unloadMinCollections = 50;
        await StartAsync();

        // Its answers are its own types (anonymous ones here), which the serializer learns: the host
        // must not keep them once the plugin is gone.
        (await SendAsync(HttpMethod.Get, "notes")).Status.Should().Be(200);

        await _manager!.ReloadAsync("board", Ct);

        (await SendAsync(HttpMethod.Get, "notes"))
            .Status.Should()
            .Be(200, "the new version answers");

        await _manager.UnloadAllAsync(Ct);

        (await SendAsync(HttpMethod.Get, "notes")).Status.Should().Be(404);
        LeakDump.IfHeld(_managerLog.Entries, Path.GetFileName(_folder));
        _managerLog
            .AtLeast(LogLevel.Warning)
            .Where(x => x.Message.Contains("did not unload"))
            .Should()
            .BeEmpty();
    }

    [Theory]
    [InlineData("../other/notes")]
    [InlineData("/api/plugins/other/notes")]
    [InlineData("https://elsewhere.test/notes")]
    [InlineData("notes?x=1")]
    [InlineData("notes/{bad-name}")]
    [InlineData("")]
    public async Task A_pattern_outside_the_plugins_own_prefix_is_refused_at_load(string pattern)
    {
        var state = await LoadAsync(
            "bad",
            Route("bad", "GET", pattern, anonymous: true, attribute: "")
        );

        state.State.Should().Be(PluginStateType.Failed);
        state.Error.Should().Contain("pattern");
        _routes.Match("bad", "GET", "notes", out _).Should().BeNull();
    }

    [Fact]
    public async Task An_anonymous_route_that_requires_a_permission_is_refused_at_load()
    {
        var state = await LoadAsync(
            "bad",
            Route(
                "bad",
                "GET",
                "notes",
                anonymous: true,
                attribute: "[RequiresPermission(\"plugin.bad.x\")]"
            )
        );

        state.State.Should().Be(PluginStateType.Failed);
        state.Error.Should().Contain("anonymous");
    }

    [Fact]
    public async Task A_page_runs_no_script_and_its_form_reaches_the_route_which_may_redirect()
    {
        PluginBuilder.Write(_folder, "auth", AUTH);
        await StartAsync();
        using var http = NoRedirects();
        var (session, _) = await _sessions!.StartAsync(PLAYER, Ct);

        var page = await http.GetAsync("/api/plugins/auth/consent", Ct);

        page.StatusCode.Should().Be(HttpStatusCode.OK);
        page.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        (await page.Content.ReadAsStringAsync(Ct)).Should().Contain("<form");
        page.Headers.GetValues("Referrer-Policy").Should().Equal("same-origin");
        page.Headers.GetValues("Content-Security-Policy")
            .Single()
            .Should()
            .Contain("default-src 'none'")
            .And.Contain("frame-ancestors 'none'");

        using var post = new HttpRequestMessage(HttpMethod.Post, "/api/plugins/auth/consent")
        {
            Content = new FormUrlEncodedContent(
                new Dictionary<string, string> { ["choice"] = "allow", ["state"] = "a b&c" }
            ),
        };

        post.Headers.Add("Cookie", $"turbo_session={session}");
        post.Headers.Add("Origin", SITE);

        var redirect = await http.SendAsync(post, Ct);

        redirect.StatusCode.Should().Be(HttpStatusCode.Found);
        redirect
            .Headers.Location!.OriginalString.Should()
            .Be($"https://client.test/cb?player={PLAYER}&choice=allow&state=a%20b%26c");
    }

    [Fact]
    public async Task A_route_any_site_may_call_answers_any_origin_and_is_never_signed_in_by_the_cookie()
    {
        PluginBuilder.Write(_folder, "auth", AUTH);
        await StartAsync();
        var (session, _) = await _sessions!.StartAsync(PLAYER, Ct);
        using var preflight = new HttpRequestMessage(
            HttpMethod.Options,
            "/api/plugins/auth/oauth/token"
        );

        preflight.Headers.Add("Origin", "https://elsewhere.test");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "mcp-protocol-version");

        var allowed = await _http!.SendAsync(preflight, Ct);

        allowed.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
        allowed
            .Headers.GetValues("Access-Control-Allow-Headers")
            .Should()
            .Equal("mcp-protocol-version");

        using var token = new HttpRequestMessage(HttpMethod.Post, "/api/plugins/auth/oauth/token")
        {
            Content = new FormUrlEncodedContent(
                new Dictionary<string, string> { ["grant_type"] = "authorization_code" }
            ),
        };

        token.Headers.Add("Origin", "https://elsewhere.test");
        token.Headers.Add("Cookie", $"turbo_session={session}");

        var answer = await _http.SendAsync(token, Ct);
        var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(Ct)).RootElement;

        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        answer.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
        answer.Headers.CacheControl!.NoStore.Should().BeTrue();
        json.GetProperty("grant").GetString().Should().Be("authorization_code");
        json.GetProperty("player")
            .ValueKind.Should()
            .Be(JsonValueKind.Null, "another site's page must not act as the browser's player");

        // The site's own routes still refuse another site's page.
        (
            await SendRawAsync(
                HttpMethod.Post,
                "consent",
                "{}",
                null,
                "https://elsewhere.test",
                "auth"
            )
        )
            .Status.Should()
            .Be(403);
    }

    [Theory]
    [InlineData("shared")]
    [InlineData("overlap/exact")]
    public async Task Origin_policy_uses_the_selected_endpoint_before_authenticating_a_cookie(
        string path
    )
    {
        await StartAsync();
        using var live = OriginPolicyRoutes();
        var (session, _) = await _sessions!.StartAsync(PLAYER, Ct);
        using var blocked = new HttpRequestMessage(HttpMethod.Post, $"/api/plugins/origins/{path}")
        {
            Content = new FormUrlEncodedContent(
                new Dictionary<string, string> { ["action"] = "change" }
            ),
        };
        blocked.Headers.Add("Origin", "https://untrusted.example.com");
        blocked.Headers.Add("Cookie", $"turbo_session={session}");

        var refused = await _http!.SendAsync(blocked, Ct);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        refused.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
        using var allowed = new HttpRequestMessage(HttpMethod.Post, $"/api/plugins/origins/{path}");
        allowed.Headers.Add("Origin", SITE);
        allowed.Headers.Add("Cookie", $"turbo_session={session}");
        var answer = await _http.SendAsync(allowed, Ct);
        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonDocument
            .Parse(await answer.Content.ReadAsStringAsync(Ct))
            .RootElement.GetProperty("player")
            .GetInt32()
            .Should()
            .Be(PLAYER);
    }

    [Theory]
    [InlineData("shared")]
    [InlineData("overlap/exact")]
    public async Task Origin_policy_preflight_uses_the_requested_method_and_first_matching_endpoint(
        string path
    )
    {
        await StartAsync();
        using var live = OriginPolicyRoutes();
        using var blocked = new HttpRequestMessage(
            HttpMethod.Options,
            $"/api/plugins/origins/{path}"
        );
        blocked.Headers.Add("Origin", "https://untrusted.example.com");
        blocked.Headers.Add("Access-Control-Request-Method", "POST");
        blocked.Headers.Add("Access-Control-Request-Headers", "x-untrusted");

        var refused = await _http!.SendAsync(blocked, Ct);

        refused.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
        refused.Headers.Contains("Access-Control-Allow-Methods").Should().BeFalse();
        using var allowed = new HttpRequestMessage(
            HttpMethod.Options,
            "/api/plugins/origins/shared"
        );
        allowed.Headers.Add("Origin", "https://untrusted.example.com");
        allowed.Headers.Add("Access-Control-Request-Method", "GET");
        var answer = await _http.SendAsync(allowed, Ct);
        answer.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
        answer.Headers.GetValues("Access-Control-Allow-Methods").Should().Equal("GET");
    }

    private IDisposable OriginPolicyRoutes()
    {
        var sharedPost = new OriginPolicyRoute("POST", "shared", false);
        var sharedGet = new OriginPolicyRoute("GET", "shared", true);
        var exactPost = new OriginPolicyRoute("POST", "overlap/exact", false);
        var templatePost = new OriginPolicyRoute("POST", "overlap/{name}", true);
        return _routes.Live(
            "origins",
            [
                new("origins", "POST", "shared", false, [], sharedPost),
                new("origins", "GET", "shared", true, [], sharedGet),
                new("origins", "POST", "overlap/exact", false, [], exactPost),
                new("origins", "POST", "overlap/{name}", true, [], templatePost),
            ]
        );
    }

    private sealed class OriginPolicyRoute(string method, string pattern, bool anyOrigin)
        : IPluginWebRoute
    {
        public string Method => method;
        public string Pattern => pattern;
        public bool Anonymous => anyOrigin;
        public bool AnyOrigin => anyOrigin;

        public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
            Task.FromResult(PluginWebResult.Ok(new { player = request.PlayerId }));
    }

    [Fact]
    public async Task A_plugins_well_known_documents_are_served_on_the_sites_root_too()
    {
        PluginBuilder.Write(_folder, "auth", AUTH);
        await StartAsync();

        var root = await _http!.GetStringAsync(
            "/.well-known/oauth-authorization-server/api/plugins/auth",
            Ct
        );
        var resource = await _http.GetStringAsync(
            "/.well-known/oauth-protected-resource/api/plugins/auth/mcp",
            Ct
        );

        root.Should()
            .Be(
                await _http.GetStringAsync(
                    "/api/plugins/auth/.well-known/oauth-authorization-server",
                    Ct
                )
            )
            .And.Contain("\"issuer\"");
        resource.Should().Contain("\"resource\"");
        (await _http.GetAsync("/.well-known/oauth-authorization-server/api/plugins/board", Ct))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_header_a_route_may_not_set_or_a_redirect_off_the_web_fails_the_call_and_is_logged()
    {
        PluginBuilder.Write(_folder, "auth", AUTH);
        await StartAsync();

        (await SendRawAsync(HttpMethod.Get, "cookie", null, null, key: "auth"))
            .Status.Should()
            .Be(500);
        (await SendRawAsync(HttpMethod.Get, "script", null, null, key: "auth"))
            .Status.Should()
            .Be(500);
        _log.AtLeast(LogLevel.Error)
            .Select(x => x.Message)
            .Should()
            .Contain(x => x.Contains("Set-Cookie"))
            .And.Contain(x => x.Contains("javascript:"));
    }

    [Fact]
    public async Task A_route_any_site_may_call_that_is_not_anonymous_is_refused_at_load()
    {
        var state = await LoadAsync(
            "bad",
            Route("bad", "POST", "token", anonymous: false, attribute: string.Empty)
                .Replace(
                    "public Task<PluginWebResult> HandleAsync",
                    "public bool AnyOrigin => true; public Task<PluginWebResult> HandleAsync"
                )
        );

        state.State.Should().Be(PluginStateType.Failed);
        state.Error.Should().Contain("lets any site call it but is not anonymous");
    }

    private HttpClient NoRedirects() =>
        new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{_port}"),
        };

    private const string AUTH = """
        using System;
        using System.Collections.Generic;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.Extensions.DependencyInjection;
        using Turbo.Contracts.Plugins;
        using Turbo.Contracts.Plugins.Exports;
        using Turbo.Contracts.Plugins.Web;

        namespace Auth;

        public sealed class AuthPlugin : ITurboPlugin
        {
            public string Key => "auth";
            public string Version => "1.0.0";
            public void ConfigureServices(IServiceCollection services, PluginManifest manifest) { }
            public Task StartAsync(IServiceProvider services, CancellationToken ct) => Task.CompletedTask;
            public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
            public Task BindExportsAsync(IExportBinder binder, IServiceProvider services) => Task.CompletedTask;
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        public sealed class ConsentPage : IPluginWebRoute
        {
            public string Method => "GET";
            public string Pattern => "consent";
            public bool Anonymous => true;

            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(PluginWebResult.Html("<form method=\"post\"><button>Allow</button></form>"));
        }

        public sealed class ConsentAnswer : IPluginWebRoute
        {
            public string Method => "POST";
            public string Pattern => "consent";
            public bool Anonymous => true;

            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(PluginWebResult.Redirect(
                    $"https://client.test/cb?player={request.PlayerId}&choice={request.Form["choice"]}&state={Uri.EscapeDataString(request.Form["state"])}"));
        }

        public sealed class TokenRoute : IPluginWebRoute
        {
            public string Method => "POST";
            public string Pattern => "oauth/token";
            public bool Anonymous => true;
            public bool AnyOrigin => true;

            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(PluginWebResult.Ok(new { grant = request.Form["grant_type"], player = request.PlayerId }) with
                {
                    Headers = new Dictionary<string, string> { ["Cache-Control"] = "no-store" },
                });
        }

        public sealed class ServerMetadata : IPluginWebRoute
        {
            public string Method => "GET";
            public string Pattern => ".well-known/oauth-authorization-server";
            public bool Anonymous => true;
            public bool AnyOrigin => true;

            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(PluginWebResult.Ok(new { issuer = "https://example.com/api/plugins/auth" }));
        }

        public sealed class ResourceMetadata : IPluginWebRoute
        {
            public string Method => "GET";
            public string Pattern => ".well-known/oauth-protected-resource/mcp";
            public bool Anonymous => true;
            public bool AnyOrigin => true;

            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(PluginWebResult.Ok(new { resource = "https://example.com/api/plugins/auth/mcp" }));
        }

        public sealed class CookieRoute : IPluginWebRoute
        {
            public string Method => "GET";
            public string Pattern => "cookie";
            public bool Anonymous => true;

            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(PluginWebResult.Ok(new { }) with
                {
                    Headers = new Dictionary<string, string> { ["Set-Cookie"] = "turbo_session=stolen" },
                });
        }

        public sealed class ScriptRoute : IPluginWebRoute
        {
            public string Method => "GET";
            public string Pattern => "script";
            public bool Anonymous => true;

            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(PluginWebResult.Redirect("javascript:alert(1)"));
        }
        """;

    private static string Route(
        string key,
        string method,
        string pattern,
        bool anonymous,
        string attribute
    ) => $$"""
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.Extensions.DependencyInjection;
        using Turbo.Contracts.Plugins;
        using Turbo.Contracts.Plugins.Exports;
        using Turbo.Contracts.Plugins.Web;
        using Turbo.Primitives.Players.Permissions;

        namespace Bad;

        public sealed class BadPlugin : ITurboPlugin
        {
            public string Key => "{{key}}";
            public string Version => "1.0.0";
            public void ConfigureServices(IServiceCollection services, PluginManifest manifest) { }
            public Task StartAsync(IServiceProvider services, CancellationToken ct) => Task.CompletedTask;
            public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
            public Task BindExportsAsync(IExportBinder binder, IServiceProvider services) => Task.CompletedTask;
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        {{attribute}}
        public sealed class TheRoute : IPluginWebRoute
        {
            public string Method => "{{method}}";
            public string Pattern => "{{pattern}}";
            public bool Anonymous => {{(anonymous ? "true" : "false")}};
            public Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct) =>
                Task.FromResult(PluginWebResult.NoContent());
        }
        """;

    private int _unloadMinCollections;

    private async Task<PluginSnapshot> LoadAsync(
        string key,
        string source,
        params IAssemblyFeatureProcessor[] processors
    )
    {
        PluginBuilder.Write(_folder, key, source);

        _manager = new PluginManager(
            new ServiceCollection().AddSingleton(_routes).BuildServiceProvider(),
            new AssemblyProcessor(processors),
            Options.Create(
                new PluginConfig
                {
                    PluginFolderPath = _folder,
                    UnloadMinCollections = _unloadMinCollections,
                }
            ),
            _managerLog
        );

        await _manager.LoadAllAsync(ct: Ct);

        return _manager.Snapshot().Single(x => x.Key == key);
    }

    private async Task StartAsync(PluginRoutesConfig? routes = null)
    {
        (await LoadAsync("board", BOARD)).State.Should().Be(PluginStateType.Loaded);

        IOptions<WebConfig> config = Options.Create(
            new WebConfig
            {
                Enabled = true,
                SiteUrl = SITE,
                ClientUrl = CLIENT + "/?sso={ticket}",
                PluginRoutes = routes ?? new PluginRoutesConfig(),
            }
        );
        var services = new ServiceCollection();

        services.AddSingleton(config);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<ILogger<PluginWebEndpoints>>(_log);
        services.AddSingleton<IDbContextFactory<TurboDbContext>>(_db);
        services.AddSingleton(Options.Create(new Turbo.Players.Configuration.OnboardingConfig()));
        services.AddSingleton(Options.Create(new Turbo.Players.Configuration.PlayerConfig()));
        services.AddSingleton<IPlayerNamePolicy>(
            new PlayerNamePolicy(Options.Create(new Turbo.Players.Configuration.PlayerConfig()))
        );
        services.AddSingleton<IPlayerAccountService, PlayerAccountService>();
        services.AddSingleton<ILoginTicketService, LoginTicketService>();
        services.AddSingleton<IPlayPolicies>(new PlayPolicies(NullLogger<PlayPolicies>.Instance));
        services.AddSingleton(_fakes.Create<ISanctionService>());
        services.AddSingleton(_fakes.Create<Orleans.IGrainFactory>());
        services.AddSingleton<IWordFilter, PassThroughWordFilter>();
        services.AddSingleton(sp => new DiscordOAuthClient(
            new HttpClient(),
            config,
            NullLogger<DiscordOAuthClient>.Instance
        ));
        services.AddSingleton<WebAccounts>();
        services.AddSingleton<WebSessions>();
        services.AddSingleton<PendingSignUps>();
        PublicApiHost.AddPublicApi(services, _fakes);
        services.AddSingleton<PlayerWebTokens>();
        services.AddSingleton<IPlayerWebTokens>(sp => sp.GetRequiredService<PlayerWebTokens>());
        services.AddSingleton<IPluginWebRoutes>(_routes);

        var provider = services.BuildServiceProvider();

        _tokens = provider.GetRequiredService<PlayerWebTokens>();
        _sessions = provider.GetRequiredService<WebSessions>();
        _server = TestWebHost.Build(
            $"http://127.0.0.1:{_port}",
            new Turbo.Web.Api.PublicApiRoutes(provider, config)
        );
        await _server.StartAsync(Ct);
        _http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_port}") };
    }

    private Task<Answer> SendAsync(
        HttpMethod method,
        string path,
        object? body = null,
        string? bearer = null,
        string? origin = null
    ) =>
        SendRawAsync(
            method,
            path,
            body is null ? null : JsonSerializer.Serialize(body),
            bearer,
            origin
        );

    private async Task<Answer> SendRawAsync(
        HttpMethod method,
        string path,
        string? body,
        string? bearer,
        string? origin = null,
        string key = "board",
        IReadOnlyDictionary<string, string>? headers = null
    )
    {
        using var request = new HttpRequestMessage(method, $"/api/plugins/{key}/{path}");

        if (body is not null)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        if (bearer is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);

        if (origin is not null)
            request.Headers.Add("Origin", origin);

        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
            request.Headers.Add(name, value);

        var response = await _http!.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);

        return new Answer(
            (int)response.StatusCode,
            text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone(),
            response.Headers.RetryAfter?.ToString()
        );
    }

    private sealed record Answer(int Status, JsonElement Json, string? RetryAfter);
}
