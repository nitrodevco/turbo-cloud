using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Configuration;
using Turbo.Admin.Grains;
using Turbo.Admin.Links;
using Turbo.Contracts.Hotel;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Security;
using Turbo.Main.Hotel;
using Turbo.Primitives.Admin.Grains;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The panel's setup page over HTTP, with a software passkey: whoever finishes a setup link may link
/// their Discord account in the same step, so the hotel's Discord sign-in is them. One that can't be
/// linked is refused before the passkey prompt, and leaves the link to try again.
/// </summary>
public sealed class AdminSetupEndpointTests : IAsyncLifetime
{
    private const string PANEL = "https://admin.example.com";
    private const string FREE = "123456789012345678";
    private const string BOBS = "223456789012345678";
    private static readonly PlayerId ALICE = new(7);
    private static readonly PlayerId BOB = new(8);

    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly HttpClient _client = new();
    private readonly SoftwareAuthenticator _authenticator = new(PANEL);
    private readonly AdminAuthGrain _auth;
    private readonly IHostedService _server;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AdminSetupEndpointTests()
    {
        foreach (var (id, name) in new[] { (ALICE, "alice"), (BOB, "bob") })
            _db.Insert(
                new PlayerEntity
                {
                    Id = id.Value,
                    Name = name,
                    Figure = "hd-180-1",
                    Gender = AvatarGenderType.Male,
                    PlayerStatus = PlayerStatusType.Offline,
                }
            );

        _db.Insert(
            new PlayerDiscordLinkEntity
            {
                PlayerEntityId = BOB.Value,
                DiscordId = BOBS,
                DiscordUsername = "bob.discord",
                PlayerEntity = null!,
            }
        );

        var config = new AdminConfig { Enabled = true, PanelUrl = PANEL };
        var options = Options.Create(config);

        _auth = new AdminAuthGrain(
            _db,
            options,
            new AdminSetupLinks(_db, options, TimeProvider.System),
            TimeProvider.System
        );
        _fakes.Instances[(typeof(IAdminAuthGrain), SingletonGrainId.GLOBAL)] = _auth;
        _fakes.Handlers["CreateDbContextAsync"] = _ => _db.CreateDbContextAsync();
        _fakes.Handlers["HasAsync"] = _ => Task.FromResult(true);
        _fakes.Handlers["GetAccountAsync"] = _ =>
            Task.FromResult(new AdminAccountSnapshot { Passkeys = [] });

        var port = TestPorts.Free();
        _client.BaseAddress = new Uri($"http://127.0.0.1:{port}");
        (_server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{port}",
            _fakes,
            NullLoggerFactory.Instance,
            config,
            configure: services =>
                services.AddSingleton<IHotelPlayers>(
                    new HostHotelPlayers(
                        _db,
                        _fakes.Create<IGrainFactory>(),
                        _fakes.Create<ISessionGateway>(),
                        _fakes.Create<ICurrencyTypeProvider>()
                    )
                )
        );
    }

    public async ValueTask InitializeAsync() => await _server.StartAsync(Ct);

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.StopAsync(CancellationToken.None);
        _authenticator.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task FinishingSetup_LinksTheDiscordTheyGave()
    {
        var token = (await _auth.CreateSetupTokenAsync(ALICE, Ct)).Token;

        (await InfoAsync(token)).GetProperty("discordLinked").GetBoolean().Should().BeFalse();
        (await FinishAsync(token, $" {FREE} ")).Should().Be(HttpStatusCode.OK);

        (await PlayerOfAsync(FREE)).Should().Be(ALICE.Value);
        _fakes.Log.Of("ReplacePasskeysAsync").Should().ContainSingle();
    }

    [Fact]
    public async Task ItIsTheirsToLeaveOut()
    {
        var token = (await _auth.CreateSetupTokenAsync(ALICE, Ct)).Token;

        (await FinishAsync(token, "")).Should().Be(HttpStatusCode.OK);

        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.PlayerDiscordLinks.CountAsync(Ct)).Should().Be(1, "bob's");
    }

    [Theory]
    [InlineData("alice.discord", "not a username")]
    [InlineData(BOBS, "already bob's")]
    public async Task OneThatCannotBeLinked_IsRefusedBeforeThePasskey_AndTheLinkStillWorks(
        string discordId,
        string why
    )
    {
        var token = (await _auth.CreateSetupTokenAsync(ALICE, Ct)).Token;

        var refused = await PostAsync("setup/passkey", new { token, discordId });

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync(Ct)).Should().Contain(why);
        (await PlayerOfAsync(BOBS)).Should().Be(BOB.Value);
        (await FinishAsync(token, FREE)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task OneTakenWhileThePasskeyWasMade_LeavesTheLinkToTryAgain()
    {
        var token = (await _auth.CreateSetupTokenAsync(ALICE, Ct)).Token;

        // The prompt was asked for without it, as if it was free then.
        (await FinishAsync(token, BOBS, asked: null)).Should().Be(HttpStatusCode.BadRequest);

        _fakes.Log.Of("ReplacePasskeysAsync").Should().BeEmpty();
        (await FinishAsync(token, FREE)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task APlayerWithADiscord_IsNotAskedForOne()
    {
        var token = (await _auth.CreateSetupTokenAsync(BOB, Ct)).Token;

        (await InfoAsync(token)).GetProperty("discordLinked").GetBoolean().Should().BeTrue();
    }

    private Task<HttpStatusCode> FinishAsync(string token, string discordId) =>
        FinishAsync(token, discordId, discordId);

    /// <summary>What the page does on submit: asks for the prompt, makes the passkey, finishes.</summary>
    private async Task<HttpStatusCode> FinishAsync(string token, string discordId, string? asked)
    {
        var prompt = await PostAsync("setup/passkey", new { token, discordId = asked });
        prompt.StatusCode.Should().Be(HttpStatusCode.OK);
        var ceremony = await prompt.Content.ReadFromJsonAsync<JsonElement>(Ct);

        return (
            await PostAsync(
                "setup/complete",
                new
                {
                    token,
                    ceremonyId = ceremony.GetProperty("ceremonyId").GetString(),
                    credential = _authenticator.Register(
                        ceremony.GetProperty("options").GetRawText()
                    ),
                    passkeyName = "laptop",
                    discordId,
                }
            )
        ).StatusCode;
    }

    private async Task<JsonElement> InfoAsync(string token) =>
        await (await PostAsync("setup/info", new { token })).Content.ReadFromJsonAsync<JsonElement>(
            Ct
        );

    private Task<HttpResponseMessage> PostAsync(string path, object body) =>
        _client.PostAsJsonAsync($"/api/admin/{path}", body, Ct);

    private async Task<int?> PlayerOfAsync(string discordId)
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db
            .PlayerDiscordLinks.Where(x => x.DiscordId == discordId)
            .Select(x => (int?)x.PlayerEntityId)
            .FirstOrDefaultAsync(Ct);
    }
}
