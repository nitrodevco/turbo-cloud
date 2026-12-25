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
using Turbo.Admin.Links;
using Turbo.Database.Configuration;
using Turbo.Database.Context;
using Turbo.Database.Entities.Permissions;
using Turbo.Database.Entities.Players;
using Turbo.Database.Migrations;
using Turbo.Main.Startup;
using Turbo.Players.Accounts;
using Turbo.Players.Configuration;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Startup;

/// <summary>
/// <c>Turbo.Main setup</c> on an empty hotel: it fills in the data asked for, a file whole or not at
/// all, and hands out the link the hotel's owner makes their account on, for as long as it has none.
/// Run again it repeats nothing.
/// </summary>
public sealed partial class SetupStartupTests : IDisposable
{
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

        var (exit, said) = await RunAsync("setup", "money", "currencies");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        said.Should()
            .Contain("What should the hotel start with?")
            .And.Contain("There is no 'money'")
            .And.Contain("Done. Start the server");
        (await CountAsync(x => x.CurrencyTypes)).Should().Be(3);
        (await CountAsync(x => x.CfhTopics)).Should().Be(0);
    }

    [Fact]
    public async Task WithNobodyToAnswer_ItFillsInEverything()
    {
        await GiveGroupsAsync();

        var (exit, _) = await RunAsync("setup");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        (await CountAsync(x => x.CfhTopics)).Should().BePositive();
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

        var (exit, said) = await RunAsync("setup --data broken");

        exit.Should().Be(DatabaseStartup.EXIT_FAILED);
        said.Should().MatchRegex(@"broken\s+failed").And.Contain("no_such_table");
        (await CountAsync(x => x.CurrencyTypes)).Should().Be(0);
        (await CountAsync(x => x.AdminSetupLinks)).Should().Be(0);
    }

    [Fact]
    public async Task DataItDoesNotHave_ChangesNothing()
    {
        var (exit, said) = await RunAsync("setup --data money");

        exit.Should().Be(DatabaseStartup.EXIT_USAGE);
        said.Should().Contain("There is no 'money'. There are: currencies, help-topics.");
        (await CountAsync(x => x.AdminSetupLinks)).Should().Be(0);
    }

    [Fact]
    public async Task WhileNobodyOwnsTheHotel_ItHandsOutTheLinkThatMakesTheOwner()
    {
        var (exit, said) = await RunAsync("setup --data none");

        exit.Should().Be(DatabaseStartup.EXIT_OK);
        said.Should()
            .Contain("Whoever opens it owns the hotel")
            .And.NotContain("Done. Start the server", "nothing changed that it has to read again");
        var options = Options.Create(new AdminConfig());
        var links = new AdminSetupLinks(_db, options, _time);
        var token = PanelPattern().Match(said).Groups[1].Value;
        (await links.FindAsync(token, Ct)).Should().Be(AdminSetupLinks.NOBODY_YET);
    }

    [Fact]
    public async Task WithAnOwner_ThereIsALinkOnlyWhenItIsAskedFor()
    {
        _db.Insert(
            new PlayerEntity
            {
                Id = 5,
                Name = "Alice",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Female,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        _db.Insert(
            new PlayerPermissionNodeEntity
            {
                PlayerEntityId = 5,
                Node = PermissionNodes.Permissions.SUPERUSER,
                Value = true,
            }
        );

        var (_, said) = await RunAsync("setup --data none");

        said.Should().Contain("The hotel's owner is Alice").And.NotContain("#token=");
        (await CountAsync(x => x.AdminSetupLinks)).Should().Be(0);

        (_, said) = await RunAsync("setup --data none --owner");

        said.Should().Contain("#token=");
        (await CountAsync(x => x.AdminSetupLinks)).Should().Be(1);
    }

    [Fact]
    public async Task AHotelFileItCannotRead_ChangesNothing()
    {
        var file = Path.Combine(_folder, "hotel.json");
        await File.WriteAllTextAsync(file, "{ \"assets\": { \"protocol\": \"gopher\" } }", Ct);

        foreach (var name in new[] { file, Path.Combine(_folder, "no-such-file.json") })
        {
            var (exit, _) = await RunAsync($"setup --data all --hotel {name}");

            exit.Should().Be(DatabaseStartup.EXIT_USAGE);
        }

        (await CountAsync(x => x.CurrencyTypes)).Should().Be(0);
        (await CountAsync(x => x.AdminSetupLinks)).Should().Be(0);
    }

    [Fact]
    public async Task APlayerMadeAfterwards_IsNobodySpecial_NotEvenTheFirstInDevelopment()
    {
        await GiveGroupsAsync();
        await RunAsync("setup --data none --no-owner", Environments.Development);

        var made = await new PlayerAccountService(
            _db,
            new PassThroughWordFilter(),
            Options.Create(new OnboardingConfig()),
            Options.Create(new PlayerConfig()),
            new PlayerNamePolicy(Options.Create(new PlayerConfig())),
            NullLogger<IPlayerAccountService>.Instance
        ).CreateAsync(new NewPlayer("Bob", null, AvatarGenderType.Male, null), Ct);

        made.Created.Should().NotBeNull();
        (await CountAsync(x => x.PlayerPermissionGroups)).Should().Be(0);
        (await CountAsync(x => x.PlayerPermissionNodes)).Should().Be(0);
    }

    [GeneratedRegex(@"/setup#token=(\S+)")]
    private static partial Regex PanelPattern();

    private Task GiveGroupsAsync() => SqlFiles.RunAsync(_db, "fresh-start/permissions.sql", Ct);

    private Task<(int Exit, string Said)> RunAsync(string line, params string[] answers) =>
        RunAsync(line, Services(Environments.Production), answers);

    private Task<(int Exit, string Said)> RunAsync(string line, string environment) =>
        RunAsync(line, Services(environment), []);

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

    private ServiceProvider Services(string environment)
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
        services.AddSingleton(
            new DatabaseMigrator(
                Options.Create(new DatabaseConfig()),
                new MySqlMigrationLock(),
                NullLogger<DatabaseMigrator>.Instance
            )
        );
        services.AddSingleton<AdminSetupLinks>();
        services.AddSingleton<AdminOwners>();
        services.AddSingleton(_fakes.Create<IGrainFactory>());
        services.AddSingleton(_fakes.Create<IPlayerAccountService>());

        return services.BuildServiceProvider();
    }

    private async Task<int> CountAsync<T>(Func<TurboDbContext, DbSet<T>> table)
        where T : class
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await table(db).CountAsync(Ct);
    }
}
