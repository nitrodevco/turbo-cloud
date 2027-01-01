using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Achievements;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Achievements;

/// <summary>
/// Habbo's achievements as a new hotel starts with them (<c>fresh-start/achievements.sql</c>): on a
/// hotel that has neither Habbo's texts nor a badge image yet they load and get in no other's way,
/// and with those in the catalog takes every one of them as it takes what staff publish.
/// </summary>
public sealed class HabboAchievementsTests : IDisposable
{
    private readonly AchievementHotel _hotel = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _hotel.Dispose();

    [Fact]
    public async Task A_new_hotel_has_them_before_their_texts_and_badges_and_under_the_numbers_they_always_had()
    {
        await StartAsync();

        var all = _hotel.Catalog.Current;

        all.Should().HaveCount(168).And.OnlyContain(x => x.Revision == 1 && x.Id == x.Order);
        all.Count(x => x.State == AchievementState.Enabled).Should().Be(55);
        all.Count(x => x.State == AchievementState.Disabled).Should().Be(99);
        all.Count(x => x.State == AchievementState.Archived).Should().Be(14);
        // A pack's and the hotel's own are numbered from 50,000.
        all.Select(x => x.Id).Should().OnlyContain(x => x > 1000 && x < 50_000);

        var online = all.Single(x => x.Key == "online");

        online.Id.Should().Be(1001);
        online
            .Levels[0]
            .Should()
            .BeEquivalentTo(
                new AchievementLevelDefinition
                {
                    Requirement = 30,
                    BadgeCode = "ACH_AllTimeHotelPresence1",
                    Score = 10,
                    Rewards = [new() { Currency = CurrencyKind.ActivityPoints(0), Amount = 50 }],
                }
            );
    }

    [Fact]
    public async Task What_they_still_lack_keeps_no_other_from_being_turned_off_or_installed()
    {
        await StartAsync();
        _hotel.Currencies.Add(CurrencyKind.ActivityPoints(0));

        await SetStateAsync("online", AchievementState.Disabled, "off");

        var report = await _hotel.InstallAsync(
            """
            [{
              "key": "walker", "category": "identity", "source": "identity.figure-change",
              "reducer": "Counter", "state": "Disabled",
              "levels": [{ "requirement": 1, "badgeCode": "ACH_Walker1" }]
            }]
            """,
            Ct
        );

        report.Sections.Single().Items.Single().Outcome.Should().Be(PluginContentOutcome.Given);
        _hotel
            .Catalog.Current.Single(x => x.Key == "online")
            .State.Should()
            .Be(AchievementState.Disabled);

        // The one being published is still asked for all it needs.
        var on = () => SetStateAsync("online", AchievementState.Enabled, "on");

        await on.Should()
            .ThrowAsync<InvalidOperationException>()
            .WithMessage("*requires the badge image ACH_AllTimeHotelPresence1.png.");
    }

    [Fact]
    public async Task With_texts_badges_and_duckets_in_the_catalog_takes_every_one_of_them()
    {
        await StartAsync();

        var codes = _hotel.Catalog.Current.SelectMany(x => x.Levels).Select(x => x.BadgeCode);

        _hotel.AddBadges([.. codes]);
        _hotel.AddBadgeTexts([.. codes.Select(AchievementBadgeCodes.BaseOf).Distinct()]);
        _hotel.Currencies.Add(CurrencyKind.ActivityPoints(0));

        await _hotel.Catalog.ImportAsync(
            [.. _hotel.Catalog.Current.Select(x => x with { Revision = 2 })],
            apply: true,
            "tests",
            "publish them all",
            "all",
            Ct
        );

        _hotel.Catalog.Current.Should().HaveCount(168).And.OnlyContain(x => x.Revision == 2);
    }

    private async Task StartAsync()
    {
        await SqlFiles.RunAsync(_hotel.Db, "fresh-start/achievements.sql", Ct);
        await _hotel.Catalog.ReloadAsync(Ct);
    }

    private Task SetStateAsync(string key, AchievementState state, string operationId) =>
        _hotel.Catalog.SetStateAsync(key, state, apply: true, "tests", "test", operationId, Ct);
}
