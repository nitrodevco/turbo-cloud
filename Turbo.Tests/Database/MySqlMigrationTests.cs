using System.Diagnostics;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using MySqlConnector;
using Turbo.Database.Configuration;
using Turbo.Database.Context;
using Turbo.Database.Migrations;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Database;

/// <summary>
/// The migrator against a real MySQL or MariaDB: the real lock between real sessions, and the
/// emulator's own 47 migrations applied to an empty database. Skipped unless
/// <c>TURBO_TEST_MYSQL</c> names a server with rights to create databases, without a database
/// name, for example <c>server=127.0.0.1;port=3307;user=root;password=...</c>. Each test makes
/// and drops a database of its own.
/// </summary>
public sealed class MySqlMigrationTests : IAsyncLifetime
{
    private static readonly string? SERVER = Environment.GetEnvironmentVariable("TURBO_TEST_MYSQL");

    /// <summary>
    /// For a database migrated partway first: it has applied migrations, so the migrator refuses
    /// the drops later in the history (<c>DropBuildersClubFurnitureOfferId</c>, for one) without
    /// the operator's say-so. These tests are about what the later migrations do to rows, not the
    /// guard, which <c>DatabaseMigratorTests</c> covers.
    /// </summary>
    private static readonly MigrationRunOptions DROPS_ALLOWED = new() { AllowDestructive = true };

    private readonly string _database = "turbo_test_" + Guid.NewGuid().ToString("N")[..12];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string ConnectionString =>
        new MySqlConnectionStringBuilder(SERVER!) { Database = _database }.ConnectionString;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        if (SERVER is null)
            return;

        await using var connection = new MySqlConnection(SERVER);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS `{_database}`";
        await command.ExecuteNonQueryAsync();
    }

    private static void RequireServer() =>
        Assert.SkipUnless(SERVER is not null, "TURBO_TEST_MYSQL is not set");

    private TurboDbContext Context(string? database = null)
    {
        var connectionString = database is null
            ? ConnectionString
            : new MySqlConnectionStringBuilder(SERVER!) { Database = database }.ConnectionString;

        var options = new DbContextOptionsBuilder<TurboDbContext>()
            .UseMySql(connectionString, ServerVersion.AutoDetect(SERVER!), mysql =>
                mysql.MigrationsAssembly("Turbo.Database")
            )
            .Options;

        return new TurboDbContext(options);
    }

    private static DatabaseMigrator Migrator(
        MigrationMode mode = MigrationMode.Auto,
        int? lockSeconds = null,
        CapturingLogger<DatabaseMigrator>? log = null
    ) =>
        new(
            Options.Create(
                new DatabaseConfig
                {
                    Migrate = mode,
                    // The hotel's own wait unless a test shortens it: the second of two servers
                    // started together waits out a whole run from empty, tens of seconds here.
                    MigrationLockSeconds = lockSeconds ?? new DatabaseConfig().MigrationLockSeconds,
                    // A database the migrator creates has nothing to lose; one migrated partway
                    // first passes DROPS_ALLOWED.
                    AllowDestructiveMigrations = false,
                }
            ),
            new MySqlMigrationLock(),
            log ?? new CapturingLogger<DatabaseMigrator>()
        );

    private static int KnownMigrations(DbContext db) =>
        db.GetService<IMigrationsAssembly>().Migrations.Count;

    [Fact]
    public async Task ADatabaseThatDoesNotExist_IsCreated_AndGetsEveryCoreMigration()
    {
        RequireServer();
        var log = new CapturingLogger<DatabaseMigrator>();
        await using var db = Context();

        var result = await Migrator(log: log).MigrateAsync(db, "core", null, Ct);

        result.Outcome.Should().Be(MigrationOutcome.Applied);
        result.Applied.Should().HaveCount(KnownMigrations(db));
        (await db.Database.GetPendingMigrationsAsync(Ct)).Should().BeEmpty();
        log.Entries.Select(x => x.Message)
            .Should()
            .Contain(x => x.Contains("creating the database"));
    }

    [Fact]
    public async Task AMigratedDatabase_IsUpToDateTheSecondTime_AndChecksOut()
    {
        RequireServer();
        await using var db = Context();
        await Migrator().MigrateAsync(db, "core", null, Ct);

        var again = await Migrator().MigrateAsync(db, "core", null, Ct);
        var check = await Migrator(MigrationMode.Check).MigrateAsync(db, "core", null, Ct);

        again.Outcome.Should().Be(MigrationOutcome.UpToDate);
        check.Outcome.Should().Be(MigrationOutcome.UpToDate);
    }

    [Fact]
    public async Task CheckMode_RefusesAnEmptyDatabase_AndLeavesItEmpty()
    {
        RequireServer();
        await using var db = Context();

        var act = () => Migrator(MigrationMode.Check).MigrateAsync(db, "core", null, Ct);

        await act.Should().ThrowAsync<MigrationException>().WithMessage("*behind*");
        (
            await db.GetService<Microsoft.EntityFrameworkCore.Storage.IRelationalDatabaseCreator>()
                .ExistsAsync(Ct)
        )
            .Should()
            .BeFalse("checking must not create anything");
    }

    [Fact]
    public async Task TwoServersStartedTogether_TakeTurns_AndEveryMigrationIsAppliedOnce()
    {
        RequireServer();
        await using var first = Context();
        await using var second = Context();

        var results = await Task.WhenAll(
            Migrator().MigrateAsync(first, "core", null, Ct),
            Migrator().MigrateAsync(second, "core", null, Ct)
        );

        results.Sum(x => x.Applied.Count).Should().Be(KnownMigrations(first));
        results.Count(x => x.Outcome == MigrationOutcome.Applied).Should().Be(1);
        results.Count(x => x.Outcome == MigrationOutcome.UpToDate).Should().Be(1);
        (await first.Database.GetAppliedMigrationsAsync(Ct))
            .Should()
            .HaveCount(KnownMigrations(first));
    }

    [Fact]
    public async Task AMigratorWaitsOutALockAnotherSessionHolds_ThenTimesOutWithAReadableMessage()
    {
        RequireServer();
        await using var db = Context();
        var held = await new MySqlMigrationLock().AcquireAsync(
            ConnectionString,
            TimeSpan.FromSeconds(5),
            Ct
        );

        var clock = Stopwatch.StartNew();
        var act = () => Migrator(lockSeconds: 2).MigrateAsync(db, "core", null, Ct);

        await act.Should().ThrowAsync<MigrationException>().WithMessage("*Another process*");
        clock
            .Elapsed.Should()
            .BeGreaterThan(TimeSpan.FromSeconds(1.5))
            .And.BeLessThan(TimeSpan.FromSeconds(15));

        // Nothing was changed while it waited, and once the holder is done the run goes through.
        await held.DisposeAsync();
        (await Migrator().MigrateAsync(db, "core", null, Ct))
            .Outcome.Should()
            .Be(MigrationOutcome.Applied);
    }

    [Fact]
    public async Task TheLockIsFreeAgainTheMomentItsHolderIsGone()
    {
        RequireServer();
        var migrationLock = new MySqlMigrationLock();
        var first = await migrationLock.AcquireAsync(ConnectionString, TimeSpan.FromSeconds(5), Ct);
        await first.DisposeAsync();

        var clock = Stopwatch.StartNew();
        var second = await migrationLock.AcquireAsync(
            ConnectionString,
            TimeSpan.FromSeconds(5),
            Ct
        );
        await second.DisposeAsync();

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task ALockHeldOnOneDatabase_DoesNotBlockAnother()
    {
        RequireServer();
        var other = _database + "_b";
        var migrationLock = new MySqlMigrationLock();
        await using var held = await migrationLock.AcquireAsync(
            ConnectionString,
            TimeSpan.FromSeconds(5),
            Ct
        );

        try
        {
            await using var db = Context(other);

            var result = await Migrator(lockSeconds: 2).MigrateAsync(db, "other", null, Ct);

            result.Outcome.Should().Be(MigrationOutcome.Applied);
        }
        finally
        {
            await using var connection = new MySqlConnection(SERVER);
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = $"DROP DATABASE IF EXISTS `{other}`";
            await command.ExecuteNonQueryAsync(Ct);
        }
    }

    [Fact]
    public async Task ADatabaseAheadOfTheCode_IsRefused_AndIsNotChanged()
    {
        RequireServer();
        await using var db = Context();
        await Migrator().MigrateAsync(db, "core", null, Ct);
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`) VALUES ('29991231000000_FromTheFuture', '9.0.0')",
            Ct
        );

        var act = () => Migrator().MigrateAsync(db, "core", null, Ct);

        await act.Should()
            .ThrowAsync<MigrationException>()
            .WithMessage("*29991231000000_FromTheFuture*newer version*");
    }

    [Fact]
    public async Task AServerThatCannotBeReached_IsReportedAsOneMigrationProblem()
    {
        RequireServer();
        var unreachable = new MySqlConnectionStringBuilder(SERVER!)
        {
            Port = 1,
            Database = _database,
            ConnectionTimeout = 2,
        }.ConnectionString;

        var act = () =>
            new MySqlMigrationLock().AcquireAsync(unreachable, TimeSpan.FromSeconds(1), Ct);

        await act.Should()
            .ThrowAsync<MigrationException>()
            .WithMessage("*Cannot lock the database*");
    }

    [Fact]
    public async Task APartiallyMigratedDatabase_ResumesWhereItStopped()
    {
        RequireServer();
        await using var db = Context();
        var known = db.GetService<IMigrationsAssembly>()
            .Migrations.Keys.Order(StringComparer.Ordinal)
            .ToList();
        await db.Database.MigrateAsync(known[20], Ct);

        var result = await Migrator().MigrateAsync(db, "core", DROPS_ALLOWED, Ct);

        result.Applied.Should().Equal(known.Skip(21));
    }

    [Fact]
    public async Task MonsterplantsWithoutABody_GetOneOfTheTwelve_InTheirOwnPalette()
    {
        RequireServer();
        await using var db = Context();
        await db.Database.MigrateAsync("20261007195550_AddSongs", Ct);
        await db.Database.OpenConnectionAsync(Ct);
        await db.Database.ExecuteSqlRawAsync("SET FOREIGN_KEY_CHECKS = 0", Ct);
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO `pets` (`id`, `player_id`, `name`, `type_id`, `palette_id`, `breed_id`, `color`, `custom_parts`, `watered_at`) VALUES "
                + "(13, 1, 'old plant', 16, 4, 4, 'FFFFFF', NULL, NOW()), "
                + "(24, 1, 'empty plant', 16, 7, 7, 'FFFFFF', '', NOW()), "
                + "(30, 1, 'shaped plant', 16, 2, 2, 'FFFFFF', '1 9 2', NOW()), "
                + "(41, 1, 'dog', 0, 3, 3, 'FFFFFF', NULL, NOW())",
            Ct
        );

        await Migrator().MigrateAsync(db, "core", DROPS_ALLOWED, Ct);

        var parts = await db
            .Pets.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => x.CustomParts)
            .ToListAsync(Ct);

        parts.Should().Equal("1 2 4", "1 1 7", "1 9 2", null);
    }

    [Fact]
    public async Task CfhTopics_AreTheEvidencedSet_AndATopicAHotelChangedIsKept()
    {
        RequireServer();
        await using var db = Context();
        await db.Database.MigrateAsync("20261009114100_AddCfhReportSources", Ct);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE `cfh_topics` SET `enabled` = 0 WHERE `id` = 14",
            Ct
        );

        await Migrator().MigrateAsync(db, "core", DROPS_ALLOWED, Ct);

        var topics = await db.CfhTopics.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct);

        topics
            .Select(x => x.Category)
            .Distinct()
            .Should()
            .BeEquivalentTo(
                "sexual_content",
                "pii_meeting_irl",
                "scamming",
                "trolling_bad_behavior",
                "violent_behavior",
                "game_interruption",
                "unlawful_activity"
            );
        topics.Select(x => x.Name).Should().OnlyHaveUniqueItems();
        // Every official CfhTopicsInit recorded (6, 2026-10-12): Habbo's order, names and
        // consequences; 14 is the operator's.
        topics
            .Where(x => x.Enabled)
            .OrderBy(x => x.SortOrder)
            .Select(x => (x.Id, x.Name, x.Consequence))
            .Should()
            .Equal(
                (1, "explicit_sexual_talk", "auto_reply"),
                (2, "cybersex", "auto_reply"),
                (3, "sexual_webcam_images", "auto_reply"),
                (36, "sex_links", "auto_reply"),
                (39, "sexual_abuse_and_exploitation_of_children_anonymous_report", "auto_reply"),
                (6, "meet_irl", "auto_reply"),
                (8, "asking_pii", "auto_reply"),
                (9, "scamsites_promoting", "auto_reply"),
                (10, "selling_buying_accounts_or_furni", "auto_reply"),
                (11, "stealing_accounts_or_furni", "auto_reply"),
                (32, "hacking_scamming_tricks", "auto_reply"),
                (33, "fraud", "auto_reply"),
                (12, "bullying", "auto_reply"),
                (13, "habbo_name", "auto_reply"),
                (34, "inappropiate_room_group_event", "auto_reply"),
                (15, "drugs_promotion", "auto_reply"),
                (16, "gambling", "auto_reply"),
                (17, "staff_impersonation", "auto_reply"),
                (18, "minors_access", "auto_reply"),
                (19, "hate_speech", "auto_reply"),
                (20, "violent_roleplay", "auto_reply"),
                (21, "self_threatening", "self_harm_notification"),
                (22, "flooding", "auto_reply"),
                (29, "raids", "auto_reply"),
                (35, "scripting", "auto_reply"),
                (40, "unlawful_activity", "auto_reply")
            );
        topics
            .Where(x => x.Enabled)
            .OrderBy(x => x.SortOrder)
            .Select(x => x.Category)
            .Distinct()
            .Should()
            .Equal(
                "sexual_content",
                "pii_meeting_irl",
                "scamming",
                "trolling_bad_behavior",
                "violent_behavior",
                "game_interruption",
                "unlawful_activity"
            );
        topics.Select(x => x.Id).Should().NotContain([4, 5, 24, 25, 26, 27, 28, 30, 37, 41]);
        topics
            .Single(x => x.Id == 14)
            .Should()
            .Match<Turbo.Database.Entities.Moderation.CfhTopicEntity>(x =>
                x.Name == "swearing" && !x.Enabled
            );
    }

    [Fact]
    public async Task CfhTopicNames_LeaveATopicAHotelChanged()
    {
        RequireServer();
        await using var db = Context();
        await db.Database.MigrateAsync("20261009233500_SeedOfficialCfhTopicTree", Ct);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE `cfh_topics` SET `consequence` = 'mods' WHERE `id` IN (9, 30)",
            Ct
        );

        await Migrator().MigrateAsync(db, "core", DROPS_ALLOWED, Ct);

        var topics = await db.CfhTopics.AsNoTracking().ToDictionaryAsync(x => x.Id, Ct);

        topics[9].Name.Should().Be("topic_9");
        topics[30].Name.Should().Be("topic_30");
        topics.Should().NotContainKey(36);
        topics[10].Name.Should().Be("selling_buying_accounts_or_furni");
        topics[10].Consequence.Should().Be("auto_reply");
    }

    [Fact]
    public async Task ARoomLimitStaffSetUnderTheNavigator_MovesToTheRoomsUnlessTheRoomsHasOne()
    {
        RequireServer();
        await using var db = Context();
        await db.Database.MigrateAsync("20261028184335_AddFurnitureTradeReceipts", Ct);
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO `server_settings` (`setting_path`, `value`, `created_at`) VALUES "
                + "('Turbo:Navigator:MaxPlayersLimit', '100', NOW()), "
                + "('Turbo:Navigator:MaxTagLength', '40', NOW()), "
                + "('Turbo:Rooms:RoomTagMaxLength', '25', NOW())",
            Ct
        );

        await Migrator().MigrateAsync(db, "core", DROPS_ALLOWED, Ct);

        var settings = await db
            .ServerSettings.AsNoTracking()
            .ToDictionaryAsync(x => x.Path, x => x.Value, Ct);

        settings
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    ["Turbo:Rooms:MaxPlayersLimit"] = "100",
                    ["Turbo:Rooms:RoomTagMaxLength"] = "25",
                }
            );
    }

    /// <summary>
    /// A hotel as it was before a furni's number became its definition's id: definitions whose
    /// ids and sprites differ (and cross: one's id is another's sprite, so a number rewritten
    /// twice shows), and every place the hotel stored a sprite.
    /// </summary>
    private async Task SeedStoredSpriteIdsAsync(TurboDbContext db)
    {
        await db.Database.MigrateAsync("20261220050329_AddPluginContent", Ct);
        await db.Database.OpenConnectionAsync(Ct);
        await db.Database.ExecuteSqlRawAsync("SET FOREIGN_KEY_CHECKS = 0", Ct);
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO `furniture_definitions` (`id`, `sprite_id`, `name`, `type`, `category`, `logic`) VALUES "
                + "(10, 20, 'chair', 0, 1, 'default_floor'), "
                + "(20, 30, 'table', 0, 1, 'default_floor'), "
                // Two of one sprite: the older stands for it.
                + "(21, 40, 'rug', 0, 1, 'default_floor'), "
                + "(22, 40, 'rug_alt', 0, 2, 'default_floor'), "
                // A wall item of the chair's sprite.
                + "(30, 20, 'poster', 1, 1, 'default_wall'), "
                + "(40, 50, 'chest', 0, 1, 'wired_chest_furni'), "
                + "(41, 51, 'cnd', 0, 1, 'wf_cnd_var_val_match'), "
                + "(42, 52, 'slc', 0, 1, 'wf_slc_furni_with_var'), "
                + "(43, 53, 'contract', 0, 1, 'default_floor')",
            Ct
        );
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO `wired_chest_transaction_entries` (`id`, `transaction_id`, `chest_item_id`, `is_deposit`, `is_coins`, `is_wall_item`, `type_id`, `poster_id`, `count`) VALUES "
                + "(1, 1, 1, 1, 0, 0, 20, '', 2), "
                + "(2, 1, 1, 1, 0, 1, 20, '', 1), "
                + "(3, 1, 1, 1, 0, 0, 40, '', 1), "
                + "(4, 1, 1, 1, 0, 0, 30, '', 1), "
                + "(5, 1, 1, 1, 0, 0, 999, '', 1), "
                + "(6, 1, 1, 1, 1, 0, 20, '', 5)",
            Ct
        );
        // The hotel's prizes are these alone: an earlier migration seeds Habbo's introduction track.
        await db.Database.ExecuteSqlRawAsync("DELETE FROM `reward_track_prizes`", Ct);
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO `reward_track_prizes` (`id`, `reward_track_id`, `prize_id`, `required_points`, `product_type`, `reward_type_id`, `extra_params`, `name`, `furniture_definition_id`) VALUES "
                + "(1, 1, 'floor', 0, 1, '20', '', '', NULL), "
                + "(2, 1, 'wall', 0, 0, '20', '', '', NULL), "
                + "(3, 1, 'crossed', 0, 1, '30', '', '', NULL), "
                + "(4, 1, 'given', 0, 1, '999', '', '', 20), "
                + "(5, 1, 'unknown', 0, 1, '999', '', '', NULL), "
                + "(6, 1, 'words', 0, 1, 'abc', '', '', NULL), "
                + "(7, 1, 'badge', 0, 4, '20', '', '', NULL), "
                + "(8, 1, 'points', 0, 8, '20', '', '', NULL)",
            Ct
        );

        static object Furni(bool wall, int typeId) =>
            new
            {
                Type = 1,
                Amount = 2,
                ItemType = new
                {
                    IsWallItem = wall,
                    TypeId = typeId,
                    LegacyPosterId = "",
                },
            };

        var coins = new
        {
            Type = 0,
            Amount = 5,
            ItemType = (object?)null,
        };
        var contract = System.Text.Json.JsonSerializer.Serialize(
            new
            {
                wired_contract = new
                {
                    Contract = new
                    {
                        ContractId = 100,
                        Type = 2,
                        Definition = new
                        {
                            YouGive = new[]
                            {
                                new { Nodes = new[] { Furni(false, 20), coins } },
                                new { Nodes = new[] { Furni(true, 20), Furni(false, 40) } },
                            },
                            YouGet = new { Nodes = new[] { Furni(false, 30), Furni(false, 999) } },
                        },
                        PaymentMode = 0,
                    },
                },
            }
        );

        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO `furniture` (`id`, `player_id`, `definition_id`, `extra_data`) VALUES "
                + "(100, 1, 43, {0}), "
                // @class_id against a number, against a variable, and another variable against a number.
                + "(101, 1, 41, {1}), "
                + "(102, 1, 41, {2}), "
                + "(103, 1, 41, {3}), "
                + "(104, 1, 42, {4}), "
                + "(105, 1, 40, {5}), "
                // Extra data that is not JSON, on a wired box: it is passed over, not failed on.
                + "(106, 1, 41, 'not json'), "
                + "(107, 1, 41, '')",
            [
                contract,
                """{"wired":{"IntParams":[0,0,0,0,20,0,0],"VariableIds":["-101"]}}""",
                """{"wired":{"IntParams":[0,0,1,0,20,0,0],"VariableIds":["-101","-120"]}}""",
                """{"wired":{"IntParams":[0,0,0,0,20,0,0],"VariableIds":["-120"]}}""",
                """{"wired":{"IntParams":[0,1,0,30,0,0],"VariableIds":["-101"]}}""",
                """{"stuff":{"Data":{"state":"0","visuals":"false,20;true,20,5","capacity":"10"},"UniqueNumber":0,"UniqueSeries":0}}""",
            ],
            Ct
        );
    }

    /// <summary>Each stored number names the furni it named before: the definition that had the sprite.</summary>
    private async Task StoredNumbersShouldNameTheSameFurniAsync(TurboDbContext db)
    {
        (
            await db
                .WiredChestTransactionEntries.AsNoTracking()
                .OrderBy(x => x.Id)
                .Select(x => x.TypeId)
                .ToListAsync(Ct)
        )
            .Should()
            .Equal(
                [10, 30, 21, 20, 0, 20],
                "a floor and a wall sprite, the older of two, one whose sprite is another's id, one nobody had, and coins left alone"
            );

        (
            await db
                .RewardTrackPrizes.AsNoTracking()
                .OrderBy(x => x.Id)
                .Select(x => x.RewardTypeId)
                .ToListAsync(Ct)
        )
            .Should()
            .Equal(
                ["10", "30", "20", "20", "0", "0", "20", "20"],
                "a furni prize draws the definition; one whose sprite nobody had draws what it gives, or nothing; a badge and points are not furni"
            );

        var data = await db
            .Furnitures.AsNoTracking()
            .ToDictionaryAsync(x => x.Id, x => x.ExtraData, Ct);

        static int[] Ints(string json, params string[] path)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(json);

            foreach (var key in path)
                node = node![key];

            return [.. node!.AsArray().Select(x => x!.GetValue<int>())];
        }

        var definition = System.Text.Json.Nodes.JsonNode.Parse(data[100]!)!["wired_contract"]![
            "Contract"
        ]!["Definition"]!;

        static int? TypeOf(System.Text.Json.Nodes.JsonNode? node) =>
            node!["ItemType"] is { } type ? type["TypeId"]!.GetValue<int>() : null;

        definition["YouGive"]![0]!["Nodes"]!.AsArray().Select(TypeOf).Should().Equal(10, null);
        definition["YouGive"]![1]!["Nodes"]!.AsArray().Select(TypeOf).Should().Equal(30, 21);
        definition["YouGet"]!["Nodes"]!.AsArray().Select(TypeOf).Should().Equal(20, 0);

        Ints(data[101]!, "wired", "IntParams").Should().Equal(0, 0, 0, 0, 10, 0, 0);
        Ints(data[102]!, "wired", "IntParams")
            .Should()
            .Equal([0, 0, 1, 0, 20, 0, 0], "it compares with a variable, not a number");
        Ints(data[103]!, "wired", "IntParams")
            .Should()
            .Equal([0, 0, 0, 0, 20, 0, 0], "it is another variable it compares");
        Ints(data[104]!, "wired", "IntParams").Should().Equal(0, 1, 0, 20, 0, 0);

        System.Text.Json.Nodes.JsonNode.Parse(data[105]!)!["stuff"]!["Data"]!["visuals"]!
            .GetValue<string>()
            .Should()
            .BeEmpty("the chest writes what it shows again from what it holds");
        data[106].Should().Be("not json");
        data[107].Should().BeEmpty();
    }

    [Fact]
    public async Task DroppingSpriteIds_RewritesEveryStoredNumber_ToTheDefinitionThatHadTheSprite()
    {
        RequireServer();
        await using var db = Context();
        await SeedStoredSpriteIdsAsync(db);

        await Migrator().MigrateAsync(db, "core", DROPS_ALLOWED, Ct);

        await StoredNumbersShouldNameTheSameFurniAsync(db);

        // The column is gone, and so is what the rewriting worked from.
        (
            await db
                .Database.SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS `Value` FROM INFORMATION_SCHEMA.COLUMNS "
                        + "WHERE TABLE_SCHEMA = DATABASE() AND ((TABLE_NAME = 'furniture_definitions' "
                        + "AND COLUMN_NAME = 'sprite_id') OR TABLE_NAME LIKE 'furniture_sprite_%')"
                )
                .SingleAsync(Ct)
        )
            .Should()
            .Be(0);
    }

    [Fact]
    public async Task DroppingSpriteIds_RunAgainAfterItFailedPartway_RewritesTheNumbersOnce()
    {
        RequireServer();
        await using var db = Context();
        await SeedStoredSpriteIdsAsync(db);

        // The index it drops is gone, so it fails after the numbers were rewritten.
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE `furniture_definitions` DROP INDEX `IX_furniture_definitions_sprite_id_type_category`",
            Ct
        );

        var failing = () => Migrator().MigrateAsync(db, "core", DROPS_ALLOWED, Ct);

        await failing.Should().ThrowAsync<MigrationException>();

        // The operator fixes the cause and starts the server again.
        await db.Database.ExecuteSqlRawAsync(
            "CREATE INDEX `IX_furniture_definitions_sprite_id_type_category` ON `furniture_definitions` (`sprite_id`, `type`, `category`)",
            Ct
        );
        await Migrator().MigrateAsync(db, "core", DROPS_ALLOWED, Ct);

        await StoredNumbersShouldNameTheSameFurniAsync(db);
    }

    /// <summary>
    /// A new hotel has no furniture when its migrations run, and the Introduction track seeded
    /// before this one names its furni prizes by Habbo's numbers. Left as they are, each would be
    /// read as the id of whatever definition the hotel's furniture import gives that number.
    /// </summary>
    [Fact]
    public async Task DroppingSpriteIds_OnAHotelWithNoFurnitureYet_LeavesNoPrizeNamingHabbosNumber()
    {
        RequireServer();
        await using var db = Context();
        await db.Database.MigrateAsync("20261220050329_AddPluginContent", Ct);

        const string furniPrizes =
            "SELECT COUNT(*) AS `Value` FROM `reward_track_prizes` WHERE `product_type` IN (0, 1)";
        const string naming = furniPrizes + " AND `reward_type_id` <> '0'";

        var seeded = await db.Database.SqlQueryRaw<int>(furniPrizes).SingleAsync(Ct);

        seeded.Should().BePositive();
        (await db.Database.SqlQueryRaw<int>(naming).SingleAsync(Ct)).Should().Be(seeded);

        await Migrator().MigrateAsync(db, "core", DROPS_ALLOWED, Ct);

        (await db.Database.SqlQueryRaw<int>(furniPrizes).SingleAsync(Ct)).Should().Be(seeded);
        (await db.Database.SqlQueryRaw<int>(naming).SingleAsync(Ct)).Should().Be(0);
    }
}
