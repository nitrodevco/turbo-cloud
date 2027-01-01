using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Achievements;
using Turbo.Achievements.Configuration;
using Turbo.Primitives.Quests;
using Turbo.Primitives.Quests.Enums;
using Turbo.Primitives.Quests.RewardTracks;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Quests;

/// <summary>
/// Reward tracks are kept in the database, not configuration: a configured track is moved in,
/// and a saved change is what players get next, without a restart. Habbo's own tracks are
/// content staff install (the <c>habbo-reward-tracks</c> pack, <c>RewardTrackContentTests</c>).
/// </summary>
public sealed class RewardTrackStoreTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private RewardTrackConfig _config = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_type_is_counted_once_a_track_has_a_task_of_it_however_the_track_spells_it()
    {
        var store = Store();
        var track = Track("habboween2026");
        // Habbo sends its action types in upper case; the server names them in lower.
        track.Tasks[0].ActionType = "PET_OTHER_USERS_ROOM";

        store.Counts(RewardTrackActionTypes.PET_OTHER_USERS_ROOM).Should().BeFalse();

        await store.SaveAsync([track], Ct);

        store.Counts(RewardTrackActionTypes.PET_OTHER_USERS_ROOM).Should().BeTrue();
        store.Counts(RewardTrackActionTypes.DANCE).Should().BeTrue();
        store.Counts(RewardTrackActionTypes.WAVE).Should().BeFalse("no task is that any more");
        store.Counts("not_a_type").Should().BeFalse();
    }

    [Fact]
    public async Task A_saved_track_is_read_back_and_players_get_it_only_within_its_dates()
    {
        var store = Store();
        var start = new DateTime(2026, 10, 20, 0, 0, 0, DateTimeKind.Utc);
        var track = Track("habboween2026");
        track.StartsAt = start;
        track.EndsAt = start.AddDays(14);

        await store.SaveAsync([track], Ct);

        store.Tracks.Should().ContainSingle().Which.Tasks.Should().HaveCount(2);
        store.LiveAt(start.AddSeconds(-1)).Should().BeEmpty();
        store.LiveAt(start).Should().ContainSingle();
        store.LiveAt(start.AddDays(14)).Should().BeEmpty();

        // Saved again, the track is what was saved: a task taken out is gone.
        track.Tasks.RemoveAt(1);
        await store.SaveAsync([track], Ct);
        var other = Store();
        await other.ReloadAsync(Ct);

        other.Tracks.Should().ContainSingle().Which.Tasks.Should().ContainSingle();
        other.Tracks[0].StartsAt.Should().Be(start);
        other
            .Tracks[0]
            .Prizes.Should()
            .ContainSingle()
            .Which.ProductType.Should()
            .Be(ProductDisplayType.Badge);
    }

    [Fact]
    public async Task An_invalid_track_is_refused_and_nothing_is_saved()
    {
        var store = Store();
        var track = Track("t");
        track.Tasks[0].Levels =
        [
            new() { RequiredCount = 5, Points = 1 },
            new() { RequiredCount = 2, Points = 1 },
        ];

        await store
            .Invoking(x => x.SaveAsync([track], Ct))
            .Should()
            .ThrowAsync<ArgumentException>();

        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.RewardTracks.CountAsync(Ct)).Should().Be(0);
    }

    [Fact]
    public async Task A_configured_track_the_database_lacks_is_moved_in_and_the_databases_own_wins()
    {
        var saved = Track("introduction");
        saved.Theme = "blue";
        await Store().SaveAsync([saved], Ct);

        _config = new() { Tracks = [Track("introduction"), Track("custom")] };
        var store = Store();

        await store.ReloadAsync(Ct);

        store.Tracks.Select(x => x.Id).Should().Equal("introduction", "custom");
        store.Tracks[0].Theme.Should().Be("blue", "the database's Introduction is kept");
        (await store.DeleteAsync("custom", Ct)).Should().BeTrue();
        await store.ReloadAsync(Ct);
        store.Tracks.Select(x => x.Id).Should().NotContain("custom");
    }

    [Fact]
    public async Task A_disabled_track_counts_nothing_and_is_never_live()
    {
        var store = Store();
        var track = Track("t");
        track.Enabled = false;

        await store.SaveAsync([track], Ct);

        store.Counts(RewardTrackActionTypes.WAVE).Should().BeFalse();
        store.LiveAt(DateTime.UtcNow).Should().BeEmpty();
    }

    internal static RewardTrackDefinition Track(string id) =>
        new()
        {
            Id = id,
            Theme = "red",
            Premium = new()
            {
                TaskPointsBoost = 1.2,
                CostCredits = 75,
                CostDiamonds = 75,
            },
            Tasks =
            [
                new()
                {
                    Id = "wave",
                    ActionType = RewardTrackActionTypes.WAVE,
                    Levels = [new() { RequiredCount = 1, Points = 10 }],
                },
                new()
                {
                    Id = "dance",
                    ActionType = RewardTrackActionTypes.DANCE,
                    Levels =
                    [
                        new() { RequiredCount = 1, Points = 10 },
                        new() { RequiredCount = 5, Points = 20 },
                    ],
                },
            ],
            Prizes =
            [
                new()
                {
                    Id = "badge",
                    RequiredPoints = 10,
                    ProductType = ProductDisplayType.Badge,
                    RewardTypeId = "DAD18",
                },
            ],
        };

    private RewardTrackStore Store() =>
        new(_db, Options.Create(_config), NullLogger<RewardTrackStore>.Instance);

    private Task SeedAsync() => SqlFiles.RunAsync(_db, "fresh-start/reward-tracks.sql", Ct);
}
