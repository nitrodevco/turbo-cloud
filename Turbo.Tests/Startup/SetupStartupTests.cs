using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Configuration;
using Turbo.Admin.Grains;
using Turbo.Admin.Links;
using Turbo.Admin.Players;
using Turbo.Authentication;
using Turbo.Database.Configuration;
using Turbo.Database.Context;
using Turbo.Database.Entities.Admin;
using Turbo.Database.Entities.Players;
using Turbo.Database.Migrations;
using Turbo.Main.Hotel;
using Turbo.Main.Startup;
using Turbo.Players.Accounts;
using Turbo.Players.Configuration;
using Turbo.Primitives.Authentication;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Turbo.Web.Accounts;
using Turbo.Web.Configuration;
using Turbo.Web.Discord;
using Xunit;

namespace Turbo.Tests.Startup;

/// <summary>
/// <c>Turbo.Main setup</c> on an empty hotel: it fills in the data asked for, a file whole or not at
/// all, and makes the named player the owner, with links that let them in to the client and the panel
/// of the hotel once it runs, and with their Discord account linked if they give it. Run again it
/// repeats nothing.
/// </summary>
public sealed partial class SetupStartupTests : IDisposable
{
    private const string DISCORD = "123456789012345678";

    private static readonly DateTimeOffset NOW = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly ManualTimeProvider _time = new(NOW);
    private readonly string _folder = Directory.CreateTempSubdirectory("turbo-setup-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public SetupStartupTests()
    {
        // The two the tests look at; the rest is run on a real server (MySqlMigrationTests).
        foreach (var name in new[] { "currencies", "help-topics" })
            File.Copy(
                Path.Combine(StartingData.Folder, name + ".sql"),
                Path.Combine(_folder, name + ".sql")
            );
    }

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task ItFillsInWhatItIsTold_AndOnlyOnce()
    {
        var (exit, said) = await RunAsync("setup --data currencies --no-owner");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        said.Should().MatchRegex(@"currencies\s+3 rows").And.NotContain("help-topics");
        (await CountAsync(x => x.CurrencyTypes)).Should().Be(3);
        (await CountAsync(x => x.CfhTopics)).Should().Be(0);

        (_, said) = await RunAsync("setup --data all --no-owner");

        said.Should()
            .MatchRegex(@"currencies\s+filled in already")
            .And.MatchRegex(@"help-topics\s+\d+ rows");
        (await CountAsync(x => x.CurrencyTypes)).Should().Be(3);
        (await CountAsync(x => x.CfhTopics)).Should().BePositive();
    }

    [Fact]
    public async Task WithNoOptionsItAsks_AndAsksAgainForAnAnswerItCannotUse()
    {
        await GiveGroupsAsync();

        var (exit, said) = await RunAsync("setup", "money", "currencies", "no spaces", "Alice");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        said.Should()
            .Contain("What should the hotel start with?")
            .And.Contain("There is no 'money'")
            .And.Contain("Who owns the hotel?")
            .And.Contain("Made Alice");
        (await CountAsync(x => x.CurrencyTypes)).Should().Be(3);
        (await CountAsync(x => x.CfhTopics)).Should().Be(0);
        (await CountAsync(x => x.Players)).Should().Be(1);
    }

    [Fact]
    public async Task WithNobodyToAnswer_ItFillsInEverything_AndMakesNoOwner()
    {
        await GiveGroupsAsync();

        var (exit, _) = await RunAsync("setup");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        (await CountAsync(x => x.CfhTopics)).Should().BePositive();
        (await CountAsync(x => x.Players)).Should().Be(0);
    }

    [Fact]
    public async Task AFileThatFails_LeavesNothingBehind_AndStopsTheSetup()
    {
        await GiveGroupsAsync();
        await File.WriteAllTextAsync(
            Path.Combine(_folder, "broken.sql"),
            await File.ReadAllTextAsync(Path.Combine(_folder, "currencies.sql"), Ct)
                + "\nINSERT INTO `no_such_table` VALUES (1);\n",
            Ct
        );

        var (exit, said) = await RunAsync("setup --data broken --owner Alice");

        exit.Should().Be(DatabaseStartup.EXIT_FAILED);
        said.Should().MatchRegex(@"broken\s+failed").And.Contain("no_such_table");
        (await CountAsync(x => x.CurrencyTypes)).Should().Be(0);
        (await CountAsync(x => x.Players)).Should().Be(0);
    }

    [Fact]
    public async Task DataItDoesNotHave_ChangesNothing()
    {
        var (exit, said) = await RunAsync("setup --data money --owner Alice");

        exit.Should().Be(DatabaseStartup.EXIT_USAGE);
        said.Should().Contain("There is no 'money'. There are: currencies, help-topics.");
        (await CountAsync(x => x.Players)).Should().Be(0);
    }

    [Fact]
    public async Task ANewOwner_HasEveryPermission_AndGetsInToTheClientAndThePanel()
    {
        await GiveGroupsAsync();

        var (exit, said) = await RunAsync("setup --data none --owner Alice");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        var id = await OwnerAsync("Alice");

        // The links work in the hotel that starts afterwards, once each.
        var login = new AuthenticationService(_db, _time);
        var ticket = TicketPattern().Match(said).Groups[1].Value;
        (await login.GetPlayerIdFromTicketAsync(ticket, Ct)).Should().Be(id);
        (await login.GetPlayerIdFromTicketAsync(ticket, Ct)).Should().Be(0);

        var options = Options.Create(new AdminConfig());
        var panel = new AdminAuthGrain(
            _db,
            options,
            new AdminSetupLinks(_db, options, _time),
            _time
        );
        var token = PanelPattern().Match(said).Groups[1].Value;
        (await panel.RedeemSetupTokenAsync(token, Ct))!.Value.Value.Should().Be(id);
        (await panel.RedeemSetupTokenAsync(token, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task AnOwnersDiscord_SignsThemInOnTheSite_WithoutSigningUpThere()
    {
        await GiveGroupsAsync();

        var (exit, said) = await RunAsync($"setup --data none --owner Alice --discord {DISCORD}");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        said.Should().Contain("signing in to the hotel with it is signing in as Alice");
        var id = await OwnerAsync("Alice");
        (await OnTheSiteAsync(DISCORD)).Should().Be(id);

        // Again, as a script that runs twice does.
        (exit, _) = await RunAsync($"setup --data none --owner Alice --discord {DISCORD}");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        (await CountAsync(x => x.PlayerDiscordLinks)).Should().Be(1);
    }

    [Fact]
    public async Task AskedForTheirName_TheyAreAskedForTheirDiscord_UntilItIsAnId()
    {
        await GiveGroupsAsync();

        var (exit, said) = await RunAsync("setup --data none", "Alice", "alice.discord", DISCORD);

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        said.Should().Contain("Will you sign in to the hotel with Discord?");
        said.Should().Contain("17 to 20 digits, not a username");
        (await OnTheSiteAsync(DISCORD)).Should().Be(await OwnerAsync("Alice"));

        // One who has theirs linked is not asked again.
        (_, said) = await RunAsync("setup --data none", "Alice");

        said.Should().NotContain("Will you sign in to the hotel with Discord?");
    }

    [Fact]
    public async Task ADiscordThatIsAnothersPlayer_IsNotTaken_AndTheOwnerStillGetsTheirLinks()
    {
        await GiveGroupsAsync();
        await RunAsync($"setup --data none --owner Alice --discord {DISCORD}");

        var (exit, said) = await RunAsync($"setup --data none --owner Bob --discord {DISCORD}");

        exit.Should().Be(DatabaseStartup.EXIT_FAILED);
        said.Should().Contain("already Alice's").And.Contain("sso=").And.Contain("#token=");
        await OwnerAsync("Bob");
        (await OnTheSiteAsync(DISCORD)).Should().Be(await OwnerAsync("Alice"));
    }

    [Fact]
    public async Task APlayerTheHotelHas_BecomesTheOwner_AndKeepsTheirWaysIn()
    {
        await GiveGroupsAsync();
        _db.Insert(
            new PlayerEntity
            {
                Id = 5,
                Name = "Alice",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Female,
                PlayerStatus = PlayerStatusType.Offline,
                LastLoginAt = NOW.UtcDateTime,
            }
        );
        _db.Insert(
            new AdminPasskeyEntity
            {
                PlayerEntityId = 5,
                CredentialId = [1],
                PublicKey = [1],
                Name = "laptop",
            }
        );

        var (exit, said) = await RunAsync("setup --data none --owner ALICE");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        (await OwnerAsync("Alice")).Should().Be(5);
        said.Should().Contain("Found Alice").And.NotContain("sso=").And.NotContain("#token=");
        (await CountAsync(x => x.SecurityTickets)).Should().Be(0);
        (await CountAsync(x => x.AdminSetupLinks)).Should().Be(0);
    }

    [Fact]
    public async Task MakingTheOwnerAgain_ChangesNoPermission()
    {
        await GiveGroupsAsync();
        await RunAsync("setup --data none --owner Alice");
        var audited = await CountAsync(x => x.PermissionAudit);

        var (exit, said) = await RunAsync("setup --data none --owner Alice");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        said.Should().Contain("Found Alice");
        audited.Should().Be(2, "the group and the node");
        (await CountAsync(x => x.PermissionAudit)).Should().Be(audited);
        (await CountAsync(x => x.PlayerPermissionGroups)).Should().Be(1);
        (await CountAsync(x => x.PlayerPermissionNodes)).Should().Be(1);
    }

    [Fact]
    public async Task WithoutThePermissionGroups_NobodyIsMadeTheOwner()
    {
        var (exit, said) = await RunAsync("setup --data none --owner Alice");

        exit.Should().Be(DatabaseStartup.EXIT_FAILED);
        said.Should().Contain("no admin permission group");
        (await CountAsync(x => x.Players)).Should().Be(0);
    }

    [Fact]
    public async Task APlayerMadeAfterwards_IsNobodySpecial_NotEvenTheFirstInDevelopment()
    {
        await GiveGroupsAsync();
        await RunAsync("setup --data none --no-owner", Environments.Development);

        var made = await Services(Environments.Development)
            .GetRequiredService<IPlayerAccountService>()
            .CreateAsync(new NewPlayer("Bob", null, AvatarGenderType.Male, null), Ct);

        made.Created.Should().NotBeNull();
        (await CountAsync(x => x.PlayerPermissionGroups)).Should().Be(0);
        (await CountAsync(x => x.PlayerPermissionNodes)).Should().Be(0);
    }

    [Fact]
    public async Task ADevelopersLoginLink_WorksEveryTime_AndIsForTheirClient()
    {
        await GiveGroupsAsync();

        var (_, said) = await RunAsync(
            "setup --data none --owner Alice",
            Environments.Development,
            new WebConfig { ClientUrl = "http://localhost:3000/?sso={ticket}" }
        );

        said.Should().Contain("http://localhost:3000/?sso=").And.Contain("it works every time");
        var ticket = TicketPattern().Match(said).Groups[1].Value;
        var login = new AuthenticationService(_db, _time);
        _time.Advance(TimeSpan.FromDays(30));
        (await login.GetPlayerIdFromTicketAsync(ticket, Ct)).Should().BePositive();
        (await login.GetPlayerIdFromTicketAsync(ticket, Ct)).Should().BePositive();
    }

    [GeneratedRegex(@"sso=([0-9a-f]{64})")]
    private static partial Regex TicketPattern();

    [GeneratedRegex(@"/setup#token=(\S+)")]
    private static partial Regex PanelPattern();

    private Task GiveGroupsAsync() => SqlFiles.RunAsync(_db, "fresh-start/permissions.sql", Ct);

    private Task<(int Exit, string Said)> RunAsync(string line, params string[] answers) =>
        RunAsync(line, Services(Environments.Production), answers);

    private Task<(int Exit, string Said)> RunAsync(
        string line,
        string environment,
        WebConfig? web = null
    ) => RunAsync(line, Services(environment, web), []);

    private async Task<(int Exit, string Said)> RunAsync(
        string line,
        IServiceProvider services,
        string[] answers
    )
    {
        var options = SetupCommandLine.Parse(line.Split(' '));
        options.Error.Should().BeNull();
        using var input = new StringReader(string.Join('\n', answers));
        using var output = new StringWriter();

        var exit = await SetupStartup.RunCommandAsync(
            services,
            options,
            _folder,
            new SetupConsole(input, output),
            NullLogger.Instance,
            Ct
        );

        return (exit, output.ToString());
    }

    private ServiceProvider Services(string environment, WebConfig? web = null)
    {
        var services = new ServiceCollection();

        services.AddSingleton<IDbContextFactory<TurboDbContext>>(_db);
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton<IHostEnvironment>(
            new HostingEnvironment
            {
                EnvironmentName = environment,
                ContentRootFileProvider = new NullFileProvider(),
            }
        );
        services.AddSingleton(Options.Create(new DatabaseConfig { ConnectionString = "sqlite" }));
        services.AddSingleton(Options.Create(new AdminConfig()));
        services.AddSingleton(Options.Create(web ?? new WebConfig()));
        services.AddSingleton(
            new DatabaseMigrator(
                Options.Create(new DatabaseConfig()),
                new MySqlMigrationLock(),
                NullLogger<DatabaseMigrator>.Instance
            )
        );
        services.AddSingleton<ILoginTicketService>(new LoginTicketService(_db, _time));
        services.AddSingleton<AdminSetupLinks>();
        services.AddSingleton(
            new AdminSiteAccounts(
                _db,
                new HostHotelPlayers(
                    _db,
                    _fakes.Create<IGrainFactory>(),
                    _fakes.Create<ISessionGateway>(),
                    _fakes.Create<ICurrencyTypeProvider>()
                )
            )
        );
        services.AddSingleton<HotelOwners>();
        services.AddSingleton<IPlayerAccountService>(
            new PlayerAccountService(
                _db,
                new PassThroughWordFilter(),
                Options.Create(new OnboardingConfig()),
                Options.Create(new PlayerConfig()),
                new PlayerNamePolicy(Options.Create(new PlayerConfig())),
                NullLogger<IPlayerAccountService>.Instance
            )
        );

        return services.BuildServiceProvider();
    }

    /// <summary>Who the public site signs in for a Discord account; null for one it would sign up.</summary>
    private async Task<int?> OnTheSiteAsync(string discordId) =>
        (
            await new WebAccounts(
                _db,
                _fakes.Create<IPlayerAccountService>(),
                new PassThroughWordFilter(),
                new PlayerNamePolicy(Options.Create(new PlayerConfig())),
                NullLogger<WebAccounts>.Instance
            ).FindAsync(new DiscordUser(discordId, "alice.discord", null), Ct)
        )?.Value;

    private async Task<int> CountAsync<T>(Func<TurboDbContext, DbSet<T>> table)
        where T : class
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await table(db).CountAsync(Ct);
    }

    /// <summary>The id of the player called <paramref name="name"/>, seen to be an owner for good.</summary>
    private async Task<int> OwnerAsync(string name)
    {
        await using var db = await _db.CreateDbContextAsync(Ct);
        var player = await db.Players.AsNoTracking().SingleAsync(x => x.Name == name, Ct);
        var group = await db
            .PlayerPermissionGroups.AsNoTracking()
            .Include(x => x.GroupEntity)
            .SingleAsync(x => x.PlayerEntityId == player.Id, Ct);
        var node = await db
            .PlayerPermissionNodes.AsNoTracking()
            .SingleAsync(x => x.PlayerEntityId == player.Id, Ct);

        group.GroupEntity!.Name.Should().Be("admin");
        group.ExpiresAt.Should().BeNull();
        node.Node.Should().Be(PermissionNodes.Permissions.SUPERUSER);
        node.Value.Should().BeTrue();
        node.ExpiresAt.Should().BeNull();

        return player.Id;
    }
}
