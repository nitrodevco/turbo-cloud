using System.Collections.Immutable;
using System.Net.Http;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// What the panel offers a staff member on a player's page (<c>GET /api/admin/players/abilities</c>):
/// each flag is its own node and no other's. The safety lock and system accounts had none, so the
/// panel could not offer them.
/// </summary>
public sealed class PlayerAbilitiesEndpointTests : IAsyncDisposable
{
    private static readonly Dictionary<string, string> NODE_OF = new()
    {
        ["ban"] = PermissionNodes.Command.BAN,
        ["unban"] = PermissionNodes.Command.UNBAN,
        ["silence"] = PermissionNodes.Command.SILENCE,
        ["tradelock"] = PermissionNodes.Command.TRADELOCK,
        ["safetyLock"] = PermissionNodes.Command.SAFETYLOCK,
        ["disconnect"] = PermissionNodes.Command.DISCONNECT,
        ["warn"] = PermissionNodes.Command.WARN,
        ["alert"] = PermissionNodes.Command.ALERT,
        ["give"] = PermissionNodes.Command.GIVE,
        ["giveBadge"] = PermissionNodes.Command.GIVEBADGE,
        ["takeBadge"] = PermissionNodes.Command.TAKEBADGE,
        ["giveItem"] = PermissionNodes.Command.GIVEITEM,
        ["gift"] = PermissionNodes.Command.GIFT,
        ["createPlayers"] = PermissionNodes.Admin.PLAYERS_CREATE,
        ["issueTickets"] = PermissionNodes.Admin.TICKETS_ISSUE,
        ["manageAccounts"] = PermissionNodes.Admin.ACCOUNTS_MANAGE,
        ["markSystemAccounts"] = PermissionNodes.Admin.PLAYERS_SYSTEM,
    };

    private readonly Fakes _fakes = new();
    private readonly HttpClient _client = new();
    private readonly int _port = TestPorts.Free();
    private readonly IHostedService _server;

    /// <summary>The nodes the staff member holds.</summary>
    private ImmutableHashSet<string> _holds = [];

    public PlayerAbilitiesEndpointTests()
    {
        _fakes.Handlers["GetSessionAsync"] = _ =>
            Task.FromResult<AdminSessionSnapshot?>(
                new AdminSessionSnapshot
                {
                    PlayerId = 1,
                    ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
                }
            );
        _fakes.Handlers["GetResolvedAsync"] = _ =>
            Task.FromResult(ResolvedPermissionsSnapshot.EMPTY with { Granted = _holds });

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
    }

    [Fact]
    public async Task Each_flag_is_its_own_node()
    {
        await _server.StartAsync(Ct);

        (await AbilitiesAsync()).Keys.Should().BeEquivalentTo(NODE_OF.Keys);

        foreach (var (flag, node) in NODE_OF)
            (await AbilitiesAsync(node))
                .Where(x => x.Value)
                .Select(x => x.Key)
                .Should()
                .Equal([flag], $"{node} allows that alone");
    }

    private async Task<Dictionary<string, bool>> AbilitiesAsync(params string[] holds)
    {
        _holds = [PermissionNodes.Admin.PANEL, PermissionNodes.Admin.PLAYERS_VIEW, .. holds];

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"http://127.0.0.1:{_port}/api/admin/players/abilities"
        );

        request.Headers.Authorization = new("Bearer", "a-session");

        using var response = await _client.SendAsync(request, Ct);

        return JsonSerializer.Deserialize<Dictionary<string, bool>>(
            await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync(Ct)
        )!;
    }
}
