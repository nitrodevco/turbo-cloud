using FluentAssertions;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Achievements;

/// <summary>
/// The example pack of <c>docs/examples/achievements</c>, installed exactly as it is written:
/// what the docs tell a hotel owner to copy is what runs here.
/// </summary>
public sealed class AchievementExampleTests : IDisposable
{
    private readonly AchievementHotel _hotel = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _hotel.Dispose();

    [Fact]
    public async Task On_a_hotel_with_nothing_prepared_the_plan_lists_exactly_what_it_lacks()
    {
        var plan = await _hotel.PlanAsync(AchievementExamplePack.Achievements, Ct);
        var section = plan.Sections.Single();

        section.Faults.Should().BeEmpty();
        section
            .Items.Select(x => (x.Key, x.Outcome))
            .Should()
            .Equal(
                ("twelve-days-of-christmas", PluginContentOutcome.Waiting),
                ("visit-the-christmas-rooms", PluginContentOutcome.Waiting)
            );
        section
            .Items[0]
            .Missing.Should()
            .Equal(
                "badge image ACH_TwelveDaysOfChristmas1.png",
                "text badge_name_ACH_TwelveDaysOfChristmas",
                "text badge_desc_ACH_TwelveDaysOfChristmas",
                "badge image ACH_TwelveDaysOfChristmas2.png",
                "badge image ACH_TwelveDaysOfChristmas3.png",
                "badge image ACH_TwelveDaysOfChristmas4.png"
            );
        section
            .Items[1]
            .Missing.Should()
            .Equal(
                "badge image ACH_ChristmasRooms1.png",
                "text badge_name_ACH_ChristmasRooms",
                "text badge_desc_ACH_ChristmasRooms",
                "badge image ACH_ChristmasRooms2.png"
            );
    }

    [Fact]
    public async Task With_the_packs_own_texts_and_the_badge_images_both_are_given_in_one_step()
    {
        // Its gamedata/external_texts.txt is every text its achievements wait for.
        AchievementExamplePack.Prepare(_hotel);

        var install = await _hotel.InstallAsync(AchievementExamplePack.Achievements, Ct);

        install.Count(PluginContentOutcome.Given).Should().Be(2, install.Summary());

        var stored = await _hotel.StoredAsync(Ct);

        stored
            .Select(x => (x.Id, x.Key, x.Revision, x.Category, x.State))
            .Should()
            .Equal(
                (1, "twelve-days-of-christmas", 1, "christmas", AchievementState.Enabled),
                (2, "visit-the-christmas-rooms", 1, "christmas", AchievementState.Enabled)
            );
        stored[0]
            .Match.Should()
            .Be(new AchievementMatch { ValueFrom = AchievementValueSource.UtcDate });
        stored[1].Match!.Values.Should().Equal("1001", "1002", "1003");
        AchievementExamplePack.Texts.Should().ContainKey("quests.christmas.name");
    }
}
