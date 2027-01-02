using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Turbo.Database.Context;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Files;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// What a build is made from as a real MySQL says it (<c>CHECKSUM TABLE</c>), which the other tests'
/// SQLite only imitates. Skipped unless TURBO_TEST_MYSQL is set.
/// </summary>
public sealed class MySqlBuildOriginTests : IAsyncLifetime
{
    private static readonly string? SERVER = Environment.GetEnvironmentVariable("TURBO_TEST_MYSQL");

    private readonly string _database = "turbo_origin_test_" + Guid.NewGuid().ToString("N")[..12];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (SERVER is null)
            return;

        await RunAsync($"CREATE DATABASE `{_database}`");
        await RunAsync(
            $"CREATE TABLE `{_database}`.`gamedata_products` "
                + "(`id` int PRIMARY KEY, `code` varchar(255), `name` longtext, `description` longtext)"
        );
        await RunAsync(
            $"INSERT INTO `{_database}`.`gamedata_products` VALUES (1, 'a', 'Sofa', NULL), (2, 'b', 'Lamp', NULL)"
        );
    }

    public async ValueTask DisposeAsync()
    {
        if (SERVER is not null)
            await RunAsync($"DROP DATABASE IF EXISTS `{_database}`");
    }

    [Fact]
    public async Task ARowChangedByHand_IsAnotherOrigin_AndChangedBack_TheSame()
    {
        Assert.SkipUnless(SERVER is not null, "TURBO_TEST_MYSQL is not set");

        var before = await OriginAsync();

        before.Should().NotBeNull();
        (await OriginAsync()).Should().Be(before);

        await RunAsync($"UPDATE `{_database}`.`gamedata_products` SET `name` = 'Bed' WHERE id = 1");
        (await OriginAsync()).Should().NotBe(before);

        await RunAsync(
            $"UPDATE `{_database}`.`gamedata_products` SET `name` = 'Sofa' WHERE id = 1"
        );
        (await OriginAsync()).Should().Be(before);
    }

    /// <summary>The figure data is made from several tables: a change in any is another origin.</summary>
    [Fact]
    public async Task ARowChangedInTheSecondOfTwoTables_IsAnotherOrigin()
    {
        Assert.SkipUnless(SERVER is not null, "TURBO_TEST_MYSQL is not set");

        await RunAsync(
            $"CREATE TABLE `{_database}`.`gamedata_texts` "
                + "(`id` int PRIMARY KEY, `text_key` varchar(255), `value` longtext)"
        );
        await RunAsync($"INSERT INTO `{_database}`.`gamedata_texts` VALUES (1, 'a', 'Hello')");

        var before = await OriginAsync(typeof(GamedataProductEntity), typeof(GamedataTextEntity));

        before.Should().NotBeNull();

        await RunAsync($"UPDATE `{_database}`.`gamedata_texts` SET `value` = 'Bye' WHERE id = 1");
        (await OriginAsync(typeof(GamedataProductEntity), typeof(GamedataTextEntity)))
            .Should()
            .NotBe(before);
    }

    private async Task<string?> OriginAsync(params Type[] entities)
    {
        await using var db = new TurboDbContext(
            new DbContextOptionsBuilder<TurboDbContext>()
                .UseMySql(
                    new MySqlConnectionStringBuilder(SERVER!)
                    {
                        Database = _database,
                    }.ConnectionString,
                    await ServerVersion.AutoDetectAsync(SERVER!, Ct)
                )
                .Options
        );

        return entities.Length == 0
            ? await BuildOrigin.OfAsync<GamedataProductEntity>(db, "stamp", besides: null, Ct)
            : await BuildOrigin.OfAsync(db, entities, "stamp", besides: null, Ct);
    }

    private static async Task RunAsync(string sql)
    {
        await using var connection = new MySqlConnection(SERVER!);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Ct);
    }
}
