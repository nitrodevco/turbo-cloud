using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MySqlConnector;
using Turbo.Database.Context;
using Xunit;

namespace Turbo.Tests.Support;

/// <summary>
/// A database of its own on the server <c>TURBO_TEST_MYSQL</c> names, with the current schema and
/// no rows, dropped when the test ends; the test is skipped without one. For what SQLite only
/// imitates: row locks and two transactions at once.
/// </summary>
public sealed class MySqlDb : IDbContextFactory<TurboDbContext>, IAsyncDisposable
{
    private static readonly string? SERVER = Environment.GetEnvironmentVariable("TURBO_TEST_MYSQL");

    private readonly string _database = "turbo_test_" + Guid.NewGuid().ToString("N")[..12];
    private readonly DbContextOptions<TurboDbContext> _options;

    private MySqlDb(IInterceptor[] interceptors) =>
        _options = new DbContextOptionsBuilder<TurboDbContext>()
            .UseMySql(
                new MySqlConnectionStringBuilder(SERVER!) { Database = _database }.ConnectionString,
                ServerVersion.AutoDetect(SERVER!)
            )
            .AddInterceptors(interceptors)
            .Options;

    public static async Task<MySqlDb> CreateAsync(
        CancellationToken ct,
        params IInterceptor[] interceptors
    )
    {
        Assert.SkipUnless(SERVER is not null, "TURBO_TEST_MYSQL is not set");

        var db = new MySqlDb(interceptors);

        try
        {
            await using var ctx = await db.CreateDbContextAsync(ct);
            await ctx.Database.EnsureCreatedAsync(ct);

            return db;
        }
        catch
        {
            await db.DisposeAsync();

            throw;
        }
    }

    public TurboDbContext CreateDbContext() => new(_options);

    public Task<TurboDbContext> CreateDbContextAsync(CancellationToken ct = default) =>
        Task.FromResult(CreateDbContext());

    public async ValueTask DisposeAsync()
    {
        await using var ctx = await CreateDbContextAsync(CancellationToken.None);

        // Dropping every table takes a loaded server longer than a command's usual 30 seconds.
        ctx.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));

        await ctx.Database.EnsureDeletedAsync(CancellationToken.None);
    }
}
