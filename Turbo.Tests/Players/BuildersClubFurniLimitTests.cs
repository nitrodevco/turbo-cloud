using FluentAssertions;
using Turbo.Database.Entities.Players;
using Turbo.Players.Grains.Subscriptions;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Grains.Subscriptions;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// The furni a Builders Club member may borrow: the base when they join, a step for each further
/// purchase, and what an upgrade adds at once, up to Habbo's ceiling of 2,000,000. An upgrade opened
/// by somebody who never joined waits for them on top of the base.
/// </summary>
public sealed class BuildersClubFurniLimitTests : IDisposable
{
    private const int TRIAL = 10;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public BuildersClubFurniLimitTests() =>
        _db.Insert(
            new PlayerEntity
            {
                Id = 1,
                Name = "builder",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task AnUpgrade_AddsItsFurniToAMembersLimit_AndGivesNoDays()
    {
        var grain = await GrainAsync();
        await grain.ExtendAsync(SubscriptionType.BuildersClub, 31, Ct);
        var joined = await grain.GetAsync(SubscriptionType.BuildersClub, Ct);

        (await grain.RaiseFurniLimitAsync(250, Ct)).Should().BeTrue();

        var upgraded = await SavedAsync();
        upgraded.FurniLimit.Should().Be(joined.FurniLimit + 250);
        upgraded.MaxFurniLimit.Should().Be(2_000_000);
        upgraded.ExpiresAt.Should().Be(joined.ExpiresAt);
        upgraded.TotalDaysSubscribed.Should().Be(31);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(2_000_000)] // past the ceiling once the member's own limit is counted
    public async Task AnUpgradeThatDoesNotFit_IsRefused_AndChangesNothing(int furni)
    {
        var grain = await GrainAsync();
        await grain.ExtendAsync(SubscriptionType.BuildersClub, 31, Ct);
        var before = (await SavedAsync()).FurniLimit;

        (await grain.RaiseFurniLimitAsync(furni, Ct)).Should().BeFalse();

        (await SavedAsync()).FurniLimit.Should().Be(before);
    }

    [Fact]
    public async Task AnUpgradeOpenedBeforeJoining_WaitsAndIsAddedToTheBaseOnceTheyJoin()
    {
        (await (await GrainAsync()).RaiseFurniLimitAsync(600, Ct)).Should().BeTrue();

        var waiting = await SavedAsync();
        waiting.IsActive.Should().BeFalse("an upgrade is no membership");
        waiting.HasEverBeenMember.Should().BeFalse();
        waiting.FurniLimit.Should().Be(TRIAL, "it counts for a member");

        await (await GrainAsync()).ExtendAsync(SubscriptionType.BuildersClub, 31, Ct);
        var joined = (await SavedAsync()).FurniLimit;

        // What joining gives somebody who opened no upgrade.
        using var other = new BuildersClubFurniLimitTests();
        await (await other.GrainAsync()).ExtendAsync(SubscriptionType.BuildersClub, 31, Ct);
        var plain = (await other.SavedAsync()).FurniLimit;

        joined.Should().Be(plain + 600);
    }

    /// <summary>The membership as a grain woken now reads it from the player's row.</summary>
    private async Task<PlayerSubscriptionSnapshot> SavedAsync() =>
        await (await GrainAsync()).GetAsync(SubscriptionType.BuildersClub, Ct);

    private async Task<IPlayerSubscriptionGrain> GrainAsync()
    {
        var grain = GrainHarness.Create<PlayerSubscriptionGrain>(_fakes, _db);

        await grain.OnActivateAsync(Ct);

        return grain;
    }
}
