using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Navigator;
using Turbo.Navigator.Configuration;
using Turbo.Players.Providers;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Navigator.Snapshots;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Rooms.Providers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Database;

/// <summary>
/// What the files of <c>scripts/sql/fresh-start</c> give a hotel whose tables the migrations just
/// made, that each does so without the others, and that they leave a hotel with rows of its own as it
/// is.
/// </summary>
public sealed class FreshStartSqlTests : IDisposable
{
    private readonly SqliteDb _db = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    public static TheoryData<string> Files() => [.. SqlFiles.FreshStart()];

    private Task RunAsync() => SqlFiles.GiveWhatAHotelStartsWithAsync(_db, Ct);

    /// <summary>A hotel takes the groups it wants, so none may need another or take anything away.</summary>
    [Theory]
    [MemberData(nameof(Files))]
    public async Task Each_file_fills_its_tables_on_its_own_and_only_once(string file)
    {
        var before = await CountsAsync();

        await SqlFiles.RunAsync(_db, file, Ct);

        var filled = await CountsAsync();

        filled.Should().NotEqual(before);
        (await DanglingAsync()).Should().BeEmpty("a file brings every row its own rows belong to");

        await SqlFiles.RunAsync(_db, file, Ct);

        (await CountsAsync()).Should().Equal(filled);
        SqlFiles
            .Read(file)
            .Split('\n')
            .Should()
            .NotContain(
                x => Regex.IsMatch(x, "^\\s*(DELETE|TRUNCATE|UPDATE|DROP|ALTER|REPLACE)\\b"),
                "filling a hotel never costs it anything"
            );
    }

    /// <summary>
    /// The client asks for a model by letter or number (<c>RoomCreateViewCtrl</c>), and a player walks
    /// in over its door, so each must read and stand on a tile. The tile counts are the client's own,
    /// for the plans it counts without the door.
    /// </summary>
    [Fact]
    public async Task A_new_hotel_gets_every_room_model_the_client_offers_with_a_door_to_come_in_by()
    {
        await SqlFiles.RunAsync(_db, "fresh-start/room-models.sql", Ct);

        var log = new CapturingLogger<IRoomModelProvider>();
        var provider = new RoomModelProvider(_db, log);
        await provider.ReloadAsync(Ct);
        await using var db = await _db.CreateDbContextAsync(Ct);
        var rows = await db.RoomModels.AsNoTracking().ToListAsync(Ct);
        var models = rows.ToDictionary(x => x.Name, x => provider.GetModelById(x.Id));

        rows.Should().OnlyContain(x => x.Enabled && !x.Custom);
        log.AtLeast(LogLevel.Warning).Should().BeEmpty("every plan reads");
        models
            .Keys.Should()
            .BeEquivalentTo("abcdefghijklmnopqrstuvwxyz0123456789".Select(x => $"model_{x}"));
        models
            .Values.Where(x => !IsTile(x.BaseFlags[(x.DoorY * x.Width) + x.DoorX]))
            .Select(x => x.Name)
            .Should()
            .BeEmpty("a door is a tile");

        Tiles("model_a").Should().Be(104);
        Tiles("model_h").Should().Be(74);
        Tiles("model_u").Should().Be(748);
        Tiles("model_2").Should().Be(1044);

        int Tiles(string name) => models[name].BaseFlags.Count(IsTile) - 1;

        static bool IsTile(RoomTileFlags flags) => !flags.HasFlag(RoomTileFlags.Disabled);
    }

    /// <summary>
    /// Habbo's own (hhus, 2026-12-25): 17 room categories, six of them hidden, in its order, and 11
    /// event categories, whose ids the client titles them by.
    /// </summary>
    [Fact]
    public async Task A_new_hotel_gets_habbos_navigator_tabs_and_categories_in_its_order()
    {
        await SqlFiles.RunAsync(_db, "fresh-start/navigator.sql", Ct);

        using var navigator = new NavigatorProvider(
            _db,
            Options.Create(new NavigatorConfig()),
            NullLogger<NavigatorProvider>.Instance
        );
        await navigator.ReloadAsync(Ct);

        (await navigator.GetTopLevelContextsAsync())
            .Select(x => x.SearchCode)
            .Should()
            .Equal("official_view", "hotel_view", "roomads_view", "myworld_view");

        var rooms = navigator.GetFlatCategories();

        rooms
            .Select(x => x.Id)
            .Should()
            .Equal(12, 3, 10, 14, 11, 16, 17, 2, 5, 6, 15, 13, 1, 4, 7, 8, 9);
        rooms.Where(x => !x.Visible).Select(x => x.Id).Should().Equal(15, 13, 1, 4, 7, 8);
        rooms
            .Single(x => x.Id == 11)
            .Should()
            .Match<NavigatorFlatCategorySnapshot>(x =>
                x.GlobalCategoryKey == "BUILDING"
                && x.AutomaticCategoryKey == "NONE"
                && !x.Automatic
                && !x.StaffOnly
                && x.MinRank == 1
            );

        var events = navigator.GetEventCategories();

        events.Select(x => x.Id).Should().Equal(Enumerable.Range(1, 11));
        events.Where(x => !x.Visible).Select(x => x.Name).Should().Equal("Hottest Events");
    }

    [Fact]
    public async Task A_new_hotel_gets_credits_duckets_and_diamonds_the_wallet_can_name()
    {
        await RunAsync();

        var provider = new CurrencyTypeProvider(_db, NullLogger<ICurrencyTypeProvider>.Instance);
        await provider.ReloadAsync(Ct);

        Kind("credits").CurrencyType.Should().Be(CurrencyType.Credits);
        Kind("duckets").Should().Be(Points(0));
        Kind("diamonds").Should().Be(Points(5));
        provider.GetEnabledCurrencyNames().Should().HaveCount(3);

        CurrencyKind Kind(string name)
        {
            provider.TryGetCurrencyKindByName(name, out var kind).Should().BeTrue();

            return kind;
        }

        static CurrencyKind Points(int type) =>
            new() { CurrencyType = CurrencyType.ActivityPoints, ActivityPointType = type };
    }

    [Fact]
    public async Task A_new_hotel_gets_its_permission_groups_with_what_each_holds()
    {
        await RunAsync();

        await using var db = await _db.CreateDbContextAsync(Ct);
        var groups = await db
            .PermissionGroups.AsNoTracking()
            .Include(x => x.Nodes)
            .Include(x => x.Parents)
            .Include(x => x.Meta)
            .AsSplitQuery()
            .ToDictionaryAsync(x => x.Name, Ct);

        groups
            .Values.OrderBy(x => x.Weight)
            .Select(x => x.Name)
            .Should()
            .Equal(
                "default",
                "vip",
                "ambassador",
                "helper",
                "builder",
                "events",
                "trial_moderator",
                "moderator",
                "senior_moderator",
                "manager",
                "admin"
            );
        Holds("default", "chat.speak").Should().BeTrue();
        Holds("trial_moderator", "command.log").Should().BeTrue();
        Holds("moderator", "command.ban").Should().BeTrue();
        Holds("moderator", "command.safetylock").Should().BeTrue();
        Holds("moderator", "room.control.any").Should().BeFalse();
        Holds("moderator", "room.furni.steal").Should().BeFalse();
        Holds("manager", "command.gift").Should().BeTrue();
        Holds("admin", "*").Should().BeTrue();
        Holds("admin", "room.furni.steal").Should().BeFalse();
        groups["vip"].Meta.Should().Contain(x => x.Key == "limit.rooms" && x.Value == "100");
        groups
            .Values.Where(x => x.Name != "default")
            .Should()
            .OnlyContain(x => x.Parents!.Count > 0, "each inherits, in the end, from default");

        bool Holds(string group, string node) =>
            groups[group].Nodes!.Single(x => x.Node == node).Value;
    }

    /// <summary>
    /// Every official CfhTopicsInit recorded (6, 2026-10-12): Habbo's order, names and consequences.
    /// </summary>
    [Fact]
    public async Task A_new_hotel_gets_habbos_call_for_help_topics_in_its_order()
    {
        await RunAsync();

        await using var db = await _db.CreateDbContextAsync(Ct);
        var topics = await db.CfhTopics.AsNoTracking().OrderBy(x => x.SortOrder).ToListAsync(Ct);

        topics.Should().OnlyContain(x => x.Enabled);
        topics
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
                (14, "swearing", "auto_reply"),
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
    }

    [Fact]
    public async Task A_new_hotel_gets_the_root_of_both_catalogs_and_nothing_to_sell()
    {
        await RunAsync();

        await using var db = await _db.CreateDbContextAsync(Ct);
        var root = await db.CatalogPages.SingleAsync(Ct);

        root.ParentEntityId.Should().BeNull("every other page goes under it");
        root.Display.Should().Be(CatalogPageDisplay.Both);
        (await db.CatalogOffers.AnyAsync(Ct)).Should().BeFalse();
        (await db.CatalogProducts.AnyAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Every_row_belongs_to_one_that_is_there()
    {
        await RunAsync();

        (await DanglingAsync()).Should().BeEmpty("the keys are not checked while the rows go in");
    }

    [Fact]
    public async Task A_hotel_that_has_rows_keeps_what_staff_changed_and_removed()
    {
        await RunAsync();
        await using (var db = await _db.CreateDbContextAsync(Ct))
        {
            await db.CurrencyTypes.Where(x => x.Name != "credits").ExecuteDeleteAsync(Ct);
            await db.CfhTopics.Where(x => x.Id != 9).ExecuteDeleteAsync(Ct);
            await db.PermissionGroups.Where(x => x.Name != "default").ExecuteDeleteAsync(Ct);
            await db.PermissionGroupNodes.ExecuteDeleteAsync(Ct);
            await db.RewardTracks.Where(x => x.TrackId == "introduction").ExecuteDeleteAsync(Ct);
        }

        await RunAsync();

        await using var after = await _db.CreateDbContextAsync(Ct);
        (await after.CurrencyTypes.Select(x => x.Name).ToListAsync(Ct)).Should().Equal("credits");
        (await after.CfhTopics.Select(x => x.Id).ToListAsync(Ct)).Should().Equal(9);
        (await after.PermissionGroups.Select(x => x.Name).ToListAsync(Ct))
            .Should()
            .Equal("default");
        (await after.PermissionGroupNodes.CountAsync(Ct)).Should().Be(0);
        (await after.RewardTracks.Select(x => x.TrackId).ToListAsync(Ct))
            .Should()
            .Equal("habboween2026");
        (await after.CatalogPages.CountAsync(Ct)).Should().Be(1);
        (await after.PetSpeech.CountAsync(Ct)).Should().Be(99);
    }

    /// <summary>The tables with a row that belongs to one that is not there.</summary>
    private async Task<List<string>> DanglingAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db
            .Database.SqlQueryRaw<string>("SELECT \"table\" AS Value FROM pragma_foreign_key_check")
            .ToListAsync(Ct);
    }

    /// <summary>How many rows each table holds, as <c>table: rows</c>.</summary>
    private async Task<List<string>> CountsAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);
        var tables = db
            .Model.GetEntityTypes()
            .Select(x => x.GetTableName())
            .OfType<string>()
            .Distinct()
            .Order(StringComparer.Ordinal);
        var sql = string.Join(
            " UNION ALL ",
            tables.Select(x => $"SELECT '{x}: ' || COUNT(*) AS Value FROM \"{x}\"")
        );

        return await db.Database.SqlQueryRaw<string>(sql).ToListAsync(Ct);
    }
}
