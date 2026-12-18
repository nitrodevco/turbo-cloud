using System.Text.Json;
using FluentAssertions;
using Turbo.Achievements;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Xunit;

namespace Turbo.Tests.Achievements;

public sealed class HabboAchievementPackTests
{
    private static readonly HabboAchievementPack Pack = new();

    private static Dictionary<string, JsonElement> Snapshot()
    {
        using var stream = typeof(AchievementDefaults).Assembly.GetManifestResourceStream(
            "Turbo.Achievements.Resources.habbo-achievements-2026-10-02.json"
        );
        Assert.NotNull(stream);

        return JsonSerializer
            .Deserialize<JsonElement[]>(stream)!
            .ToDictionary(x => x.GetProperty("achievement").GetProperty("name").GetString()!);
    }

    /// <summary>
    /// The published name behind a definition: the record whose API id it was given, else (the
    /// hand-mapped ones) its first code without the level. A name that ends in a digit has an
    /// underscore added before the level, which is not part of the name; one that really ends in
    /// an underscore keeps it.
    /// </summary>
    private static string NameOf(
        AchievementDefinition definition,
        Dictionary<string, JsonElement> snapshot
    )
    {
        var published = snapshot.FirstOrDefault(x =>
            AchievementDefaults.UNHOOKED_ID_START
                + x.Value.GetProperty("achievement").GetProperty("id").GetInt32()
            == definition.Id
        );
        if (published.Key is not null)
            return published.Key;
        var name = definition.Levels[0].BadgeCode["ACH_".Length..^1];

        return snapshot.ContainsKey(name) ? name : name[..^1];
    }

    [Fact]
    public void EveryPublishedRecordIsInThePackOrListedAsNotRepresentable()
    {
        var snapshot = Snapshot();
        var shipped = Pack.Definitions.Select(x => NameOf(x, snapshot)).ToHashSet();
        var skipped = AchievementDefaults.NotRepresentable.Select(x => x.Name).ToHashSet();

        var missing = snapshot
            .Keys.Where(name => !shipped.Contains(name) && !skipped.Contains(name))
            .ToList();

        missing.Should().BeEmpty();
        skipped.Should().BeEquivalentTo("DailyHotelPresence", "RecycledItems");
    }

    [Fact]
    public void ThePackHoldsTheHandMappedRecordsPlusEveryOtherRepresentableOne()
    {
        AchievementDefaults.Definitions.Should().HaveCount(18);
        AchievementDefaults.Crackables.Should().HaveCount(9);
        AchievementDefaults.RoomGames.Should().HaveCount(17);
        AchievementDefaults.Crafting.Should().HaveCount(12);
        AchievementDefaults.Unhooked.Should().HaveCount(112);
        Pack.Definitions.Should().HaveCount(168);
        Pack.Version.Should().Be(7);
    }

    [Fact]
    public void IdsKeysAndBadgeCodesAreUniqueAndInsideThePacksRanges()
    {
        var definitions = Pack.Definitions;

        definitions.Select(x => x.Id).Should().OnlyHaveUniqueItems();
        definitions
            .Select(x => x.Key)
            .Should()
            .OnlyHaveUniqueItems()
            .And.OnlyContain(x => x == x.ToLowerInvariant());
        definitions
            .SelectMany(x => x.Levels)
            .Select(x => x.BadgeCode)
            .Should()
            .OnlyHaveUniqueItems();
        definitions.Should().OnlyContain(x => Pack.IdRanges.Any(r => r.Contains(x.Id)));
        AchievementDefaults
            .Unhooked.Select(x => x.Id)
            .Should()
            .OnlyContain(x => x >= 10003 && x <= 10334);
        new AchievementPackRegistry([Pack]).Packs.Should().ContainSingle();
    }

    [Fact]
    public void EveryOtherRecordKeepsItsPublishedCategoryAndThresholds()
    {
        var snapshot = Snapshot();

        foreach (var definition in AchievementDefaults.Unhooked)
        {
            var published = snapshot[NameOf(definition, snapshot)];

            definition
                .Category.Should()
                .Be(published.GetProperty("achievement").GetProperty("category").GetString());
            definition
                .Levels.Select(x => x.Requirement)
                .Should()
                .Equal(
                    published
                        .GetProperty("levelRequirements")
                        .EnumerateArray()
                        .Select(x => x.GetProperty("requiredScore").GetInt32())
                );
            definition
                .Id.Should()
                .Be(10000 + published.GetProperty("achievement").GetProperty("id").GetInt32());
        }
    }

    /// <summary>
    /// A level pays what official client captures recorded as its <c>levelRewardPoints</c> in
    /// <c>levelRewardPointType</c> (0, duckets), and a level no capture showed with a reward pays nothing.
    /// </summary>
    [Theory]
    [InlineData("ACH_AvatarLooks1", 50)]
    [InlineData("ACH_EmailVerification1", 20)]
    [InlineData("ACH_LegDay4", 10)]
    [InlineData("ACH_RoomDecoFurniCount8", 50)]
    [InlineData("ACH_SnowStormWin_1", 50)]
    [InlineData("ACH_Login1", 0)]
    [InlineData("ACH_LegDay7", 0)]
    public void ALevelPaysTheDucketsOfficialCapturesRecordedForIt(string badgeCode, int duckets)
    {
        var level = Pack
            .Definitions.SelectMany(x => x.Levels)
            .Single(x => x.BadgeCode == badgeCode);

        if (duckets == 0)
            level.Rewards.Should().BeEmpty();
        else
            level
                .Rewards.Should()
                .Equal(
                    new AchievementReward
                    {
                        Currency = Turbo.Primitives.Players.Wallet.CurrencyKind.ActivityPoints(0),
                        Amount = duckets,
                    }
                );
    }

    [Fact]
    public void RetiredRecordsShipArchivedAndEverythingElseDisabledOnThePlaceholderSource()
    {
        var snapshot = Snapshot();

        foreach (var definition in AchievementDefaults.Unhooked)
        {
            var state = snapshot[NameOf(definition, snapshot)]
                .GetProperty("achievement")
                .GetProperty("state")
                .GetString();

            definition
                .State.Should()
                .Be(state == "ARCHIVED" ? AchievementState.Archived : AchievementState.Disabled);
            definition.Source.Should().Be(AchievementSources.UNHOOKED);
            definition.Reducer.Should().Be(AchievementReducer.Counter);
            definition.Levels.Should().OnlyContain(x => x.Score == 10);
        }
        AchievementDefaults
            .Unhooked.Count(x => x.State == AchievementState.Archived)
            .Should()
            .Be(14);
    }

    [Fact]
    public void TheCraftingRecordsACraftRecordsAreBoundByName()
    {
        var snapshot = Snapshot();
        var byName = AchievementDefaults.Crafting.ToDictionary(x => NameOf(x, snapshot));

        byName.Keys.Should().Contain(["Atcg", "AtcgSecret", "Tokyo", "bazaar17"]);
        byName
            .Values.Should()
            .OnlyContain(x =>
                x.Source == AchievementSources.CRAFTING_CRAFTED
                && x.Reducer == AchievementReducer.Counter
                && x.State == AchievementState.Enabled
            );
        byName["Atcg"].Match!.Values.Should().Equal("atcg");
        byName["AtcgSecret"].Match!.Values.Should().Equal("atcgsecret");
    }

    [Fact]
    public void TheCrackablesRecordsCrackableFurniRecordAreBoundByName()
    {
        var snapshot = Snapshot();
        var byName = AchievementDefaults.Crackables.ToDictionary(x => NameOf(x, snapshot));

        byName
            .Keys.Should()
            .BeEquivalentTo(
                "PinataWhacker",
                "PinataBreaker",
                "Horticulturist",
                "AdvancedHorticulturist",
                "CreatureRearer",
                "EasterCreatures",
                "Farmer",
                "Restorer",
                "flamingknight"
            );
        byName["PinataWhacker"].Source.Should().Be(AchievementSources.CRACKABLE_HIT);
        byName
            .Where(x => x.Key != "PinataWhacker")
            .Should()
            .OnlyContain(x => x.Value.Source == AchievementSources.CRACKABLE_CRACKED);
        byName
            .Should()
            .OnlyContain(x =>
                x.Value.Match != null
                && x.Value.Match.Values.SequenceEqual(new[] { x.Key.ToLowerInvariant() })
                && x.Value.State == AchievementState.Enabled
                && x.Value.Reducer == AchievementReducer.Counter
            );
        // Not left on the placeholder source as well.
        AchievementDefaults
            .Unhooked.Select(x => NameOf(x, snapshot))
            .Should()
            .NotIntersectWith(byName.Keys);
    }

    [Fact]
    public void ANameEndingInADigitTakesHabbosCodesWhenKnownElseAnUnderscoreBeforeTheLevel()
    {
        var snapshot = Snapshot();
        var byName = AchievementDefaults
            .Unhooked.Concat(AchievementDefaults.Crafting)
            .ToDictionary(x => NameOf(x, snapshot));

        // Official client capture: bazaar17 level 1 is ACH_bazaar171; hotel texts ACH_bazaar171..1710.
        byName["bazaar17"]
            .Levels.Select(x => x.BadgeCode)
            .Should()
            .Equal(Enumerable.Range(1, 10).Select(x => $"ACH_bazaar17{x}"));
        // The single levels of Profile1 and Profile2 (same capture, texts ACH_Profile1/2).
        byName["Profile1"].Levels.Select(x => x.BadgeCode).Should().Equal("ACH_Profile1");
        byName["Profile2"].Levels.Select(x => x.BadgeCode).Should().Equal("ACH_Profile2");
    }

    [Fact]
    public void TheTwoRecordsThatCannotBeShippedFaithfullySaySoWhy() =>
        AchievementDefaults
            .NotRepresentable.Should()
            .BeEquivalentTo(
                new[]
                {
                    ("DailyHotelPresence", "The record has no levels."),
                    ("RecycledItems", "Its thresholds do not strictly rise."),
                }
            );
}
