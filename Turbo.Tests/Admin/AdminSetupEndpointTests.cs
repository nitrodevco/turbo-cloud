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
using Turbo.Players.Accounts;
using Turbo.Players.Configuration;
using Turbo.Players.Grains;
using Turbo.Players.Grains.Permissions;
using Turbo.Players.Permissions;
using Turbo.Primitives.Admin.Grains;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.Grains.Permissions;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The panel's setup page over HTTP, with a software passkey: whoever finishes a setup link may link
/// their Discord account in the same step, so the hotel's Discord sign-in is them. One that can't be
/// linked is refused before the passkey prompt, and leaves the link to try again. On the link the
/// server's own command hands out they pick their username first, and own the hotel from there on.
/// </summary>
public sealed class AdminSetupEndpointTests : IAsyncLifetime
{
    private const string PANEL = "https://admin.example.com";
    private const string FREE = "123456789012345678";
    private const string BOBS = "223456789012345678";
    private static readonly PlayerId ALICE = new(7);
    private static readonly PlayerId BOB = new(8);

    /// <summary>The next player the hotel gets.</summary>
    private static readonly PlayerId NEW = new(9);

    private readonly Fakes _fakes = new();
    private readonly SqliteDb _db = new();
    private readonly HttpClient _client = new();
    private readonly SoftwareAuthenticator _authenticator = new(PANEL);
    private readonly AdminSetupLinks _links;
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

        _links = new AdminSetupLinks(_db, options, TimeProvider.System);
        _auth = new AdminAuthGrain(_db, options, _links, TimeProvider.System);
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
                services
                    .AddSingleton<IHotelPlayers>(
                        new HostHotelPlayers(
                            _db,
                            _fakes.Create<IGrainFactory>(),
                            _fakes.Create<ISessionGateway>(),
                            _fakes.Create<ICurrencyTypeProvider>()
                        )
                    )
                    .AddSingleton<IPlayerAccountService>(
                        new PlayerAccountService(
                            _db,
                            new PassThroughWordFilter(),
                            Options.Create(new OnboardingConfig()),
                            Options.Create(new PlayerConfig()),
                            new PlayerNamePolicy(Options.Create(new PlayerConfig())),
                            NullLogger<IPlayerAccountService>.Instance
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

    [Fact]
    public async Task TheOwner_PicksTheirUsername_AndHasEveryPermission_ThePanelAndTheirDiscord()
    {
        var token = await OwnersLinkAsync();

        (await InfoAsync(token)).GetProperty("needsAccount").GetBoolean().Should().BeTrue();
        (await PostAsync("setup/passkey", new { token }))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest, "there is nobody to make a passkey for yet");

        var picked = await PostAsync("setup/account", new { token, name = "Carol" });

        picked.StatusCode.Should().Be(HttpStatusCode.OK);
        var info = await picked.Content.ReadFromJsonAsync<JsonElement>(Ct);
        info.GetProperty("playerName").GetString().Should().Be("Carol");
        info.GetProperty("needsAccount").GetBoolean().Should().BeFalse();

        // Again, as one who came back to the page does: they are still who they said.
        await PostAsync("setup/account", new { token, name = "Dave" });
        (await FinishAsync(token, FREE)).Should().Be(HttpStatusCode.OK);

        (await OwnersAsync()).Should().Equal(NEW.Value);
        (await PlayerOfAsync(FREE)).Should().Be(NEW.Value);
        _fakes.Log.Of("ReplacePasskeysAsync").Should().ContainSingle().Which.Key.Should().Be(9L);
        (await PostAsync("setup/info", new { token }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized, "the link is spent");
        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.Players.CountAsync(Ct)).Should().Be(3);
    }

    [Fact]
    public async Task APlayerTheHotelHas_IsTheOwner_OnlyOnceTheySayItIsThem()
    {
        var token = await OwnersLinkAsync();

        var taken = await PostAsync("setup/account", new { token, name = "ALICE" });

        taken.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await OwnersAsync()).Should().BeEmpty();

        var isMe = await PostAsync(
            "setup/account",
            new
            {
                token,
                name = "ALICE",
                isExisting = true,
            }
        );

        isMe.StatusCode.Should().Be(HttpStatusCode.OK);
        (await OwnersAsync()).Should().Equal(ALICE.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no spaces here")]
    public async Task ANameTheOwnerCannotHave_LeavesTheLinkToTryAgain(string name)
    {
        var token = await OwnersLinkAsync();

        (await PostAsync("setup/account", new { token, name }))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);

        (await OwnersAsync()).Should().BeEmpty();
        (await PostAsync("setup/account", new { token, name = "Carol" }))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task WithoutThePermissionGroups_NobodyIsMadeTheOwner()
    {
        var token = await OwnersLinkAsync(withGroups: false);

        var refused = await PostAsync("setup/account", new { token, name = "Carol" });

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync(Ct)).Should().Contain("setup --data permissions");
        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.Players.CountAsync(Ct)).Should().Be(2);
    }

    [Fact]
    public async Task AnyOtherSetupLink_MakesNobodyTheOwner()
    {
        await OwnersLinkAsync();
        var token = (await _auth.CreateSetupTokenAsync(BOB, Ct)).Token;

        var answer = await PostAsync(
            "setup/account",
            new
            {
                token,
                name = "bob",
                isExisting = true,
            }
        );

        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        (await OwnersAsync()).Should().BeEmpty();
        (await PostAsync("setup/account", new { token = "none", name = "Carol" }))
            .StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// The link <c>Turbo.Main setup</c> hands out, in a hotel whose players and permissions are real.
    /// </summary>
    private async Task<string> OwnersLinkAsync(bool withGroups = true)
    {
        var directory = GrainHarness.Create<PermissionGroupDirectoryGrain>(_fakes, _db);
        _fakes.Instances[(typeof(IPermissionGroupDirectoryGrain), SingletonGrainId.GLOBAL)] =
            directory;
        _fakes.Instances[(typeof(IPlayerDirectoryGrain), SingletonGrainId.GLOBAL)] =
            new PlayerDirectoryGrain(
                _db,
                Options.Create(new PlayerConfig()),
                NullLogger<IPlayerDirectoryGrain>.Instance
            );

        if (withGroups)
            await SqlFiles.RunAsync(_db, "fresh-start/permissions.sql", Ct);

        await directory.ReloadAsync(Ct);

        var registry = new PermissionRegistry([new CorePermissionNodeSource()]);
        _fakes.Handlers["get_Current"] = _ => registry;

        foreach (var player in new[] { ALICE, BOB, NEW })
        {
            var permissions = GrainHarness.Create<PlayerPermissionGrain>(_fakes, _db, player.Value);
            GrainHarness.Replace(permissions, _fakes.Create<IPermissionRegistryProvider>());
            GrainHarness.Get<PlayerPermissionLiveState>(permissions).Groups =
                await directory.GetSnapshotAsync(Ct);
            _fakes.Instances[(typeof(IPlayerPermissionGrain), (long)player.Value)] = permissions;
        }

        return (await _links.CreateAsync(AdminSetupLinks.NOBODY_YET, Ct)).Token;
    }

    /// <summary>Who is in the admin group and may make other admins, both for good.</summary>
    private async Task<int[]> OwnersAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);
        var admins = await db
            .PlayerPermissionGroups.Where(x =>
                x.GroupEntity!.Name == AdminOwners.GROUP && x.ExpiresAt == null
            )
            .Select(x => x.PlayerEntityId)
            .ToArrayAsync(Ct);
        var superusers = await db
            .PlayerPermissionNodes.Where(x =>
                x.Node == PermissionNodes.Permissions.SUPERUSER && x.Value && x.ExpiresAt == null
            )
            .Select(x => x.PlayerEntityId)
            .ToArrayAsync(Ct);

        admins.Should().Equal(superusers);

        return admins;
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
