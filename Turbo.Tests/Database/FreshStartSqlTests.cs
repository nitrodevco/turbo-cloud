using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Players.Providers;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Wallet;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Database;

/// <summary>
/// What <c>scripts/sql/fresh-start.sql</c> gives a hotel whose tables the migrations just made, and
/// that it leaves a hotel that has rows of its own as it is.
/// </summary>
public sealed class FreshStartSqlTests : IDisposable
{
    private readonly SqliteDb _db = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    private Task RunAsync() => SqlFiles.GiveWhatAHotelStartsWithAsync(_db, Ct);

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
    public async Task A_new_hotel_gets_a_catalog_root_and_three_club_memberships_on_a_hidden_page()
    {
        await RunAsync();

        await using var db = await _db.CreateDbContextAsync(Ct);
        var root = await db.CatalogPages.SingleAsync(x => x.ParentEntityId == null, Ct);
        var club = await db.CatalogPages.SingleAsync(x => x.ParentEntityId == root.Id, Ct);
        var offers = await db
            .CatalogOffers.Where(x => x.CatalogPageEntityId == club.Id)
            .OrderBy(x => x.SortOrder)
            .Select(x => new
            {
                x.LocalizationId,
                x.CostCredits,
                x.Id,
            })
            .ToListAsync(Ct);
        var products = await db.CatalogProducts.ToDictionaryAsync(x => x.CatalogOfferEntityId, Ct);

        root.Display.Should().Be(CatalogPageDisplay.Both);
        club.Display.Should().Be(CatalogPageDisplay.Invisible);
        offers
            .Select(x => (x.LocalizationId, x.CostCredits, products[x.Id].SubscriptionDays))
            .Should()
            .Equal(
                ("habbo_club_1_month", 25, 31),
                ("habbo_club_3_months", 60, 93),
                ("habbo_club_12_months", 200, 372)
            );
    }

    [Fact]
    public async Task Every_row_belongs_to_one_that_is_there()
    {
        await RunAsync();

        await using var db = await _db.CreateDbContextAsync(Ct);

        (
            await db
                .Database.SqlQueryRaw<string>(
                    "SELECT \"table\" AS Value FROM pragma_foreign_key_check"
                )
                .ToListAsync(Ct)
        )
            .Should()
            .BeEmpty("the keys are not checked while the rows go in");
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
        (await after.CatalogPages.CountAsync(Ct)).Should().Be(2);
        (await after.PetSpeech.CountAsync(Ct)).Should().Be(99);
    }
}
