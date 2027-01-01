using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Configuration;
using Turbo.Database.Context;
using Turbo.Database.Migrations;
using Turbo.Main.Startup;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Startup;

/// <summary>
/// <c>Turbo.Main migrate --status</c>, which a deploy goes by before it closes the hotel
/// (<c>scripts/ploi/deploy.sh</c>): its exit code tells an update that deletes data from any other.
/// </summary>
public sealed class DatabaseStatusTests : IDbContextFactory<TurboDbContext>, IDisposable
{
    private const string DROPS_A_COLUMN = "DropBuildersClubFurnitureOfferId";
    private const string ADDS_TABLES = "AddClientReleases";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public DatabaseStatusTests() => _connection.Open();

    public void Dispose() => _connection.Dispose();

    /// <summary>The hotel's own context, as the migrations are only those of that type: SqliteDb has one of its own.</summary>
    public TurboDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<TurboDbContext>().UseSqlite(_connection).Options);

    [Fact]
    public async Task ADatabaseWithEveryMigration_IsUpToDate()
    {
        await AppliedAllButAsync(null);

        (await StatusAsync()).Exit.Should().Be(DatabaseStartup.EXIT_OK);
    }

    [Fact]
    public async Task OneThatIsBehind_ByWhatDeletesNothing_CanBeMigrated()
    {
        await AppliedAllButAsync(ADDS_TABLES);

        (await StatusAsync()).Exit.Should().Be(DatabaseStartup.EXIT_PENDING);
    }

    [Fact]
    public async Task OneThatWouldLoseData_IsToldApart_AndWhatItWouldLoseIsNamed()
    {
        await AppliedAllButAsync(DROPS_A_COLUMN);

        var (exit, said) = await StatusAsync();

        exit.Should().Be(DatabaseStartup.EXIT_DELETES);
        said.Should()
            .Contain(x => x.Contains(DROPS_A_COLUMN) && x.Contains("drops column"))
            .And.NotContain(x => x.Contains(ADDS_TABLES));
        (await StatusAsync(allowed: true)).Exit.Should().Be(DatabaseStartup.EXIT_PENDING);
    }

    /// <summary>The history of a database that had each migration of this version but the one named.</summary>
    private async Task AppliedAllButAsync(string? name)
    {
        await using var db = CreateDbContext();
        var history = db.GetService<IHistoryRepository>();
        var known = db.GetService<IMigrationsAssembly>().Migrations.Keys.ToList();

        known.Should().Contain(x => name == null || x.EndsWith(name));
        await db.Database.ExecuteSqlRawAsync(history.GetCreateScript(), Ct);

        foreach (var id in known)
            if (name is null || !id.EndsWith(name, StringComparison.Ordinal))
                await db.Database.ExecuteSqlRawAsync(
                    history.GetInsertScript(new HistoryRow(id, "11.0.0")),
                    Ct
                );
    }

    private async Task<(int Exit, IReadOnlyList<string> Said)> StatusAsync(bool allowed = false)
    {
        var config = Options.Create(
            new DatabaseConfig { ConnectionString = "sqlite", AllowDestructiveMigrations = allowed }
        );
        var log = new CapturingLogger<DatabaseStatusTests>();
        await using var services = new ServiceCollection()
            .AddSingleton<IDbContextFactory<TurboDbContext>>(this)
            .AddSingleton(config)
            .AddSingleton(
                new DatabaseMigrator(
                    config,
                    new MySqlMigrationLock(),
                    NullLogger<DatabaseMigrator>.Instance
                )
            )
            .BuildServiceProvider();

        var exit = await DatabaseStartup.RunCommandAsync(
            services,
            MigrateCommandLine.Parse(["migrate", "--status"]),
            log,
            Ct
        );

        return (exit, [.. log.Entries.Select(x => x.Message)]);
    }
}
