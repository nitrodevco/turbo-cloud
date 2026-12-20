using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Plugins.Enums.PluginContentOutcome;

namespace Turbo.Tests.Achievements;

/// <summary>
/// Achievements as plugin content (<c>docs/achievements.md</c>, "Achievements in a pack"): an
/// item names no number, so the hotel numbers it; a change is its next revision; what it names
/// that the hotel lacks makes it wait; and what the catalog refuses is told without stopping the
/// rest. <c>ContentSectionsTests</c> packages and uninstalls the section with the others.
/// </summary>
public sealed class AchievementContentSectionTests : IDisposable
{
    private readonly AchievementHotel _hotel = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _hotel.Dispose();

    [Fact]
    public async Task A_new_achievement_takes_the_hotels_next_number_and_a_change_is_its_next_revision()
    {
        // The hotel has one of its own, numbered as an older server numbered them.
        await _hotel.Catalog.ImportAsync([Own(1500, "own")], true, "tests", "seed", "seed", Ct);

        var first = await _hotel.InstallAsync(Pack(Hidden("walker"), Hidden("talker")), Ct);

        Outcomes(first).Should().Equal(("walker", Given), ("talker", Given));
        (await _hotel.StoredAsync(Ct))
            .Select(x => (x.Id, x.Key, x.Revision))
            .Should()
            .Equal((1500, "own", 1), (1501, "walker", 1), (1502, "talker", 1));

        var update = await _hotel.InstallAsync(
            Pack(Hidden("walker", requirement: 5), Hidden("talker")),
            Ct,
            version: "1.1.0"
        );

        Outcomes(update).Should().Equal(("walker", Updated), ("talker", Unchanged));
        (await _hotel.StoredAsync(Ct))
            .Select(x => (x.Id, x.Revision, x.Levels[0].Requirement))
            .Should()
            .Equal((1500, 1, 1), (1501, 2, 5), (1502, 1, 1));

        // Each write is one audited batch under the plugin's name, as staff's are under theirs.
        await using var db = await _hotel.Db.CreateDbContextAsync(Ct);

        (await db.AchievementAudit.OrderBy(x => x.Id).Select(x => x.Actor).ToListAsync(Ct))
            .Should()
            .Equal("tests", "plugin:pack", "plugin:pack");
    }

    [Fact]
    public async Task An_enabled_achievement_waits_for_what_the_hotel_lacks_and_is_given_once_it_has_it()
    {
        const string PACK = """
            [
              {
                "key": "walker", "category": "identity", "source": "identity.figure-change",
                "reducer": "Counter",
                "levels": [
                  { "requirement": 1, "badgeCode": "ACH_Walker1" },
                  { "requirement": 5, "badgeCode": "ACH_Walker2",
                    "rewards": [{ "currency": "activity_points:0", "amount": 10 }] }
                ]
              }
            ]
            """;

        var plan = await _hotel.PlanAsync(PACK, Ct);
        var install = await _hotel.InstallAsync(PACK, Ct);

        foreach (var report in new[] { plan, install })
        {
            var item = report.Sections.Single().Items.Single();

            item.Outcome.Should().Be(Waiting);
            item.Missing.Should()
                .Equal(
                    "currency activity_points:0",
                    "badge image ACH_Walker1.png",
                    "text badge_name_ACH_Walker",
                    "text badge_desc_ACH_Walker",
                    "badge image ACH_Walker2.png"
                );
        }

        (await _hotel.StoredAsync(Ct)).Should().BeEmpty();

        _hotel.Currencies.Add(CurrencyKind.ActivityPoints(0));
        _hotel.AddBadges("ACH_Walker1", "ACH_Walker2");
        _hotel.AddBadgeTexts("ACH_Walker");

        Outcomes(await _hotel.InstallAsync(PACK, Ct)).Should().Equal(("walker", Given));

        var walker = (await _hotel.StoredAsync(Ct)).Single();

        walker.State.Should().Be(AchievementState.Enabled);
        walker
            .Levels[1]
            .Rewards.Should()
            .Equal(
                new AchievementReward
                {
                    Handler = AchievementReward.WALLET,
                    Currency = CurrencyKind.ActivityPoints(0),
                    Amount = 10,
                }
            );
    }

    [Fact]
    public async Task An_achievement_over_a_source_no_plugin_registered_waits_for_it()
    {
        var pack = Pack(Hidden("heist", source: "myplugin.heist-completed"));

        var waiting = await _hotel.InstallAsync(pack, Ct);

        waiting
            .Sections.Single()
            .Items.Single()
            .Should()
            .BeEquivalentTo(
                new PluginContentItemReport(
                    "heist",
                    Waiting,
                    null,
                    ["source myplugin.heist-completed (version 1)"],
                    null
                )
            );

        using var registered = _hotel.Catalog.RegisterSources([
            new AchievementSourceDefinition(
                "myplugin.heist-completed",
                1,
                AchievementReducer.Counter
            ),
        ]);

        Outcomes(await _hotel.InstallAsync(pack, Ct)).Should().Equal(("heist", Given));
    }

    [Fact]
    public async Task What_the_catalog_refuses_is_told_and_the_rest_is_given()
    {
        var report = await _hotel.InstallAsync(
            Pack(
                Hidden("first"),
                Hidden("second", badge: "ACH_First1"),
                """{ "key": "empty", "category": "identity", "source": "identity.figure-change", "reducer": "Counter", "state": "Disabled" }""",
                Hidden("third")
            ),
            Ct
        );

        report
            .Sections.Single()
            .Items.Select(x => (x.Key, x.Outcome, x.Reason))
            .Should()
            .Equal(
                ("first", Given, null),
                ("second", Refused, "Achievement badge codes cannot collide across the catalog."),
                ("empty", Refused, "Invalid achievement identity, units or packet limits."),
                ("third", Given, null)
            );

        // A refused one takes no number.
        (await _hotel.StoredAsync(Ct))
            .Select(x => (x.Id, x.Key))
            .Should()
            .Equal((1, "first"), (2, "third"));
    }

    [Fact]
    public async Task An_item_without_a_key_or_with_a_currency_that_is_none_is_unreadable()
    {
        var report = await _hotel.InstallAsync(
            Pack(
                """{ "category": "identity", "source": "identity.figure-change", "reducer": "Counter" }""",
                """
                { "key": "rich", "category": "identity", "source": "identity.figure-change", "reducer": "Counter",
                  "levels": [{ "requirement": 1, "badgeCode": "ACH_Rich1", "rewards": [{ "currency": "duckets", "amount": 5 }] }] }
                """,
                """{ "key": "numbered", "id": 7, "category": "identity", "source": "identity.figure-change", "reducer": "Counter" }""",
                Hidden("fine")
            ),
            Ct
        );
        var section = report.Sections.Single();

        Outcomes(report).Should().Equal(("fine", Given));
        section.Faults.Should().HaveCount(3);
        section.Faults[0].Why.Should().Be("It has no key.");
        section.Faults[1].Why.Should().StartWith("A reward names the currency duckets");
        // A pack names no number: the hotel gives an achievement its own.
        section.Faults[2].Item.Should().NotBe("fine");
    }

    [Fact]
    public async Task A_hotel_that_has_the_achievement_adopts_an_equal_one_and_keeps_one_that_differs()
    {
        // As an older server installed its Habbo pack: its own numbers, a later revision.
        await _hotel.Catalog.ImportAsync(
            [Own(1001, "online") with { Revision = 2 }, Own(10042, "talker")],
            true,
            "tests",
            "seed",
            "seed",
            Ct
        );

        var pack = Pack(Hidden("online"), Hidden("talker", requirement: 9));
        var report = await _hotel.InstallAsync(pack, Ct);

        report
            .Sections.Single()
            .Items.Select(x => (x.Key, x.Outcome, x.TargetId, x.Reason))
            .Should()
            .Equal(
                ("online", Adopted, "1001", null),
                ("talker", Kept, "10042", "The hotel has its own, which differs.")
            );
        (await _hotel.StoredAsync(Ct))
            .Select(x => (x.Id, x.Revision, x.Levels[0].Requirement))
            .Should()
            .Equal((1001, 2, 1), (10042, 1, 1));

        // Told to overwrite, the pack's is the next revision of the hotel's own achievement.
        var overwritten = await _hotel.InstallAsync(pack, Ct, overwrite: true);

        Outcomes(overwritten).Should().Equal(("online", Unchanged), ("talker", Updated));
        (await _hotel.StoredAsync(Ct))
            .Select(x => (x.Id, x.Revision, x.Levels[0].Requirement))
            .Should()
            .Equal((1001, 2, 1), (10042, 2, 9));
    }

    [Fact]
    public async Task An_achievement_players_progressed_cannot_be_given_fewer_levels()
    {
        const string TWO = """
            { "key": "walker", "category": "identity", "source": "identity.figure-change", "reducer": "Counter", "state": "Disabled",
              "levels": [{ "requirement": 1, "badgeCode": "ACH_Walker1" }, { "requirement": 5, "badgeCode": "ACH_Walker2" }] }
            """;

        await _hotel.InstallAsync(Pack(TWO), Ct);

        var update = await _hotel.InstallAsync(Pack(Hidden("walker")), Ct, version: "1.1.0");

        update
            .Sections.Single()
            .Items.Single()
            .Reason.Should()
            .Be(
                "An existing achievement identity, source, reducer or level count cannot be reinterpreted."
            );
        (await _hotel.StoredAsync(Ct)).Single().Levels.Should().HaveCount(2);
    }

    /// <summary>An achievement nobody is shown, so it needs no badge image and no texts.</summary>
    private static string Hidden(
        string key,
        int requirement = 1,
        string? badge = null,
        string source = AchievementSources.FIGURE
    ) => $$"""
        {
          "key": "{{key}}", "category": "identity", "source": "{{source}}", "reducer": "Counter",
          "state": "Disabled",
          "levels": [{ "requirement": {{requirement}}, "badgeCode": "{{badge ?? BadgeOf(key)}}" }]
        }
        """;

    /// <summary>The hotel's own definition that <see cref="Hidden"/> of the same key equals.</summary>
    private static AchievementDefinition Own(int id, string key) =>
        new()
        {
            Id = id,
            Key = key,
            Revision = 1,
            Category = "identity",
            Source = AchievementSources.FIGURE,
            Reducer = AchievementReducer.Counter,
            State = AchievementState.Disabled,
            Levels = [new() { Requirement = 1, BadgeCode = BadgeOf(key) }],
        };

    private static string BadgeOf(string key) => $"ACH_{char.ToUpperInvariant(key[0])}{key[1..]}1";

    private static string Pack(params string[] items) => $"[{string.Join(",", items)}]";

    private static IEnumerable<(string Key, PluginContentOutcome Outcome)> Outcomes(
        PluginContentReport report
    ) => report.Sections.Single().Items.Select(x => (x.Key, x.Outcome));
}
