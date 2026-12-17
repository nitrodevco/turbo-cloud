using System.Collections.Immutable;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Achievements.Grains;
using Turbo.Database.Entities.Achievements;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Achievements.Snapshots;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Messages.Outgoing.Game.Lobby;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Achievements;

/// <summary>
/// A player's achievement resolutions as their furni's windows show them: the achievements to
/// pick from with the next level of each, the one picked counting to its level, the trophy it
/// becomes when that is reached in time and the withered furni when it is not. What a furni shows
/// is told back to it; only the windows are sent.
/// </summary>
public sealed class PlayerResolutionGrainTests : IDisposable
{
    private const int PLAYER = 1;
    private const int OTHER = 2;
    private const int ROOM = 7;
    private const int STATUE = 90;
    private const int OTHER_STATUE = 91;
    private const int DEFINITION = 500;

    private const int ROOM_ENTRY = 10;
    private const int RESPECT = 11;
    private const int RANKING = 12;
    private const int RETIRED = 13;

    private readonly FurnitureWorld _world = new();
    private readonly ManualTimeProvider _clock = new(
        new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero)
    );
    private readonly Catalog _catalog = new(
        Achievement(ROOM_ENTRY, "RoomEntry", unitDivisor: 1, 5, 20, 50),
        Achievement(RESPECT, "Respect", unitDivisor: 60, 1, 10),
        Achievement(RANKING, "Ranking", unitDivisor: 1, 1) with
        {
            Reducer = AchievementReducer.Rank,
        },
        Achievement(RETIRED, "Retired", unitDivisor: 1, 1) with
        {
            State = AchievementState.Archived,
        }
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public PlayerResolutionGrainTests()
    {
        _world.AddPlayer(PLAYER, "resolver");
        _world.AddPlayer(OTHER, "other");
        _world.AddDefinition(DEFINITION, "ny2013_res", "achievement_resolution");
        _world.AddRoom(ROOM, PLAYER);
        _world.AddFurni(STATUE, PLAYER, DEFINITION, ROOM);
        _world.AddFurni(OTHER_STATUE, PLAYER, DEFINITION, ROOM);
        _world.Fakes.Handlers[nameof(IPlayerGrain.GetSummaryAsync)] = call =>
            Task.FromResult(Summary(Convert.ToInt32(call.Key)));
        LoadedRooms(ROOM);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_new_furni_offers_the_next_level_of_every_achievement_that_counts()
    {
        Progress(ROOM_ENTRY, value: 7, level: 1);
        Progress(RESPECT, value: 600, level: 2);

        await Grain().OpenAsync(Statue(), Ct);

        var offer = Sent<AchievementResolutionsMessageComposer>().Should().ContainSingle().Subject;

        offer.ObjectId.Should().Be((RoomObjectId)STATUE);
        offer.SecondsLeft.Should().Be(30 * 86400);
        // Not the ranking, whose place is no progress, nor the retired one. A complete one is
        // shown at its last level.
        offer
            .Achievements.Should()
            .Equal(
                new ResolutionChoiceSnapshot
                {
                    AchievementId = ROOM_ENTRY,
                    Level = 1,
                    RequiredLevel = 2,
                    BadgeCode = "ACH_RoomEntry2",
                    State = ResolutionChoiceState.Available,
                },
                new ResolutionChoiceSnapshot
                {
                    AchievementId = RESPECT,
                    Level = 2,
                    RequiredLevel = 2,
                    BadgeCode = "ACH_Respect2",
                    State = ResolutionChoiceState.AllLevelsCompleted,
                }
            );
    }

    [Fact]
    public async Task A_hotel_picks_the_achievements_their_order_and_the_date()
    {
        await Grain()
            .OpenAsync(
                Statue() with
                {
                    Achievements = ["respect", "Unknown", "RoomEntry"],
                    EndsAtUtc = Now.AddHours(1),
                },
                Ct
            );

        var offer = Sent<AchievementResolutionsMessageComposer>().Single();

        offer.Achievements.Select(x => x.AchievementId).Should().Equal(RESPECT, ROOM_ENTRY);
        offer.SecondsLeft.Should().Be(3600);
    }

    // The client's grid has room for twenty and does not scroll.
    [Fact]
    public async Task Without_a_choice_of_the_hotels_no_more_are_offered_than_the_picker_shows()
    {
        var catalog = new Catalog([
            .. Enumerable.Range(100, 30).Select(id => Achievement(id, $"Many{id}", 1, 1)),
        ]);

        await Grain(catalog: catalog).OpenAsync(Statue(), Ct);

        Sent<AchievementResolutionsMessageComposer>()
            .Single()
            .Achievements.Select(x => x.AchievementId)
            .Should()
            .Equal(Enumerable.Range(100, 20));
    }

    [Fact]
    public async Task Picking_one_starts_it_and_opens_its_progress()
    {
        Progress(ROOM_ENTRY, value: 7, level: 1);

        await Grain().MakeAsync(Statue(), ROOM_ENTRY, Ct);

        Resolution(STATUE)
            .Should()
            .BeEquivalentTo(
                new
                {
                    PlayerEntityId = PLAYER,
                    AchievementId = ROOM_ENTRY,
                    Level = 2,
                    BadgeCode = "ACH_RoomEntry2",
                    EndsAt = Now.AddDays(30),
                    ReachedAt = (DateTime?)null,
                }
            );
        Shown()
            .Should()
            .Equal(
                (
                    STATUE,
                    new ShowResolutionInteraction
                    {
                        State = ResolutionStates.IN_PROGRESS,
                        EndsAtUtc = Now.AddDays(30),
                    }
                )
            );
        Sent<AchievementResolutionProgressMessageComposer>()
            .Should()
            .Equal(
                new AchievementResolutionProgressMessageComposer
                {
                    ObjectId = STATUE,
                    AchievementId = ROOM_ENTRY,
                    BadgeCode = "ACH_RoomEntry2",
                    Progress = 7,
                    Total = 20,
                    SecondsLeft = 30 * 86400,
                }
            );
    }

    [Fact]
    public async Task Progress_is_counted_in_the_units_the_level_asks_for()
    {
        Progress(RESPECT, value: 250, level: 1);

        await Grain().MakeAsync(Statue(), RESPECT, Ct);

        var progress = Sent<AchievementResolutionProgressMessageComposer>().Single();

        (progress.Progress, progress.Total).Should().Be((4, 10));
    }

    [Theory]
    [InlineData(RESPECT)] // Complete.
    [InlineData(RANKING)]
    [InlineData(RETIRED)]
    [InlineData(999)]
    public async Task One_that_is_not_offered_cannot_be_picked(int achievementId)
    {
        Progress(RESPECT, value: 600, level: 2);

        await Grain().MakeAsync(Statue(), achievementId, Ct);

        Resolution(STATUE).Should().BeNull();
        Shown().Should().BeEmpty();
    }

    [Fact]
    public async Task A_furni_runs_one_resolution_and_an_achievement_one_furni()
    {
        await Grain().MakeAsync(Statue(), ROOM_ENTRY, Ct);

        await Grain().MakeAsync(Statue(), RESPECT, Ct);
        await Grain().MakeAsync(Statue(OTHER_STATUE), ROOM_ENTRY, Ct);

        Resolution(STATUE)!.AchievementId.Should().Be(ROOM_ENTRY);
        Resolution(OTHER_STATUE).Should().BeNull();

        await Grain().OpenAsync(Statue(OTHER_STATUE), Ct);

        Sent<AchievementResolutionsMessageComposer>()
            .Single()
            .Achievements.Select(x => x.State)
            .Should()
            .Equal(ResolutionChoiceState.InProgress, ResolutionChoiceState.Available);
    }

    [Fact]
    public async Task Resetting_gives_the_furni_another_choice()
    {
        await Grain().MakeAsync(Statue(), ROOM_ENTRY, Ct);

        await Grain().ResetAsync(Statue(), Ct);

        Resolution(STATUE).Should().BeNull();
        Shown()[^1]
            .Should()
            .Be((STATUE, new ShowResolutionInteraction { State = ResolutionStates.NOT_STARTED }));
    }

    [Fact]
    public async Task Reaching_the_level_in_time_makes_it_a_trophy()
    {
        await Grain().MakeAsync(Statue(), ROOM_ENTRY, Ct);
        _clock.Advance(TimeSpan.FromDays(2));
        Progress(ROOM_ENTRY, value: 5, level: 1);

        await Grain().OnLevelCompletedAsync(ROOM_ENTRY, Ct);

        Sent<AchievementResolutionCompletedMessageComposer>()
            .Should()
            .Equal(
                new AchievementResolutionCompletedMessageComposer
                {
                    FurniName = "ny2013_res",
                    BadgeCode = "ACH_RoomEntry1",
                }
            );
        Resolution(STATUE)!.ReachedAt.Should().Be(Now);
        Shown()[^1]
            .Should()
            .Be(
                (
                    STATUE,
                    new ShowResolutionInteraction
                    {
                        State = ResolutionStates.ACHIEVED,
                        BadgeCode = "ACH_RoomEntry1",
                        PlayerName = "resolver",
                        Date = "19-12-2026",
                    }
                )
            );
    }

    [Fact]
    public async Task Another_achievements_level_or_a_lower_one_leaves_it_running()
    {
        Progress(ROOM_ENTRY, value: 5, level: 1);
        await Grain().MakeAsync(Statue(), ROOM_ENTRY, Ct);
        Progress(RESPECT, value: 60, level: 1);

        await Grain().OnLevelCompletedAsync(RESPECT, Ct);
        await Grain().OnLevelCompletedAsync(ROOM_ENTRY, Ct);

        Resolution(STATUE)!.ReachedAt.Should().BeNull();
        Sent<AchievementResolutionCompletedMessageComposer>().Should().BeEmpty();
    }

    // The player is told at once; the furni, in a room nobody is in, when that room loads.
    [Fact]
    public async Task A_furni_in_a_room_that_is_not_loaded_learns_it_when_it_is_next_settled()
    {
        await Grain().MakeAsync(Statue(), ROOM_ENTRY, Ct);
        LoadedRooms();
        Progress(ROOM_ENTRY, value: 5, level: 1);

        await Grain().OnLevelCompletedAsync(ROOM_ENTRY, Ct);

        Sent<AchievementResolutionCompletedMessageComposer>().Should().ContainSingle();
        Shown().Should().ContainSingle();

        _clock.Advance(TimeSpan.FromDays(60));
        await Grain().SettleAsync(Statue(), Ct);

        Shown()[^1].Show.State.Should().Be(ResolutionStates.ACHIEVED);
        Sent<AchievementResolutionCompletedMessageComposer>().Should().ContainSingle();
    }

    // The tell may be lost (the silo stopped right after the award): the progress still says so.
    [Fact]
    public async Task A_level_nobody_told_it_about_is_found_when_the_furni_asks()
    {
        await Grain().MakeAsync(Statue(), ROOM_ENTRY, Ct);
        Progress(ROOM_ENTRY, value: 5, level: 1);
        _clock.Advance(TimeSpan.FromDays(60));

        await Grain().SettleAsync(Statue(), Ct);

        Shown()[^1].Show.State.Should().Be(ResolutionStates.ACHIEVED);
        Sent<AchievementResolutionCompletedMessageComposer>().Should().ContainSingle();
    }

    [Fact]
    public async Task Out_of_time_it_withers_and_a_level_reached_after_changes_nothing()
    {
        await Grain().MakeAsync(Statue(), ROOM_ENTRY, Ct);
        _clock.Advance(TimeSpan.FromDays(30));

        await Grain().SettleAsync(Statue(), Ct);
        Progress(ROOM_ENTRY, value: 5, level: 1, at: Now.AddSeconds(1));
        await Grain().OnLevelCompletedAsync(ROOM_ENTRY, Ct);
        await Grain().ResetAsync(Statue(), Ct);
        await Grain().MakeAsync(Statue(), RESPECT, Ct);

        Shown()
            .Skip(1)
            .Select(x => x.Show.State)
            .Should()
            .Equal(ResolutionStates.FAILED, ResolutionStates.FAILED);
        Sent<AchievementResolutionCompletedMessageComposer>().Should().BeEmpty();
        Resolution(STATUE)!.AchievementId.Should().Be(ROOM_ENTRY);
    }

    [Fact]
    public async Task After_the_hotels_date_a_furni_that_was_never_started_withers()
    {
        var late = Statue() with { EndsAtUtc = Now };

        await Grain().OpenAsync(late, Ct);
        await Grain().MakeAsync(late, ROOM_ENTRY, Ct);

        Shown()
            .Should()
            .Equal((STATUE, new ShowResolutionInteraction { State = ResolutionStates.FAILED }));
        Sent<AchievementResolutionsMessageComposer>().Should().BeEmpty();
        Resolution(STATUE).Should().BeNull();
    }

    [Fact]
    public async Task A_furni_handed_on_unfinished_starts_over_and_a_trophy_stays_one()
    {
        await Grain().MakeAsync(Statue(), ROOM_ENTRY, Ct);
        await Grain().MakeAsync(Statue(OTHER_STATUE), RESPECT, Ct);
        Progress(RESPECT, value: 60, level: 1);
        await Grain().OnLevelCompletedAsync(RESPECT, Ct);
        HandOn(STATUE);
        HandOn(OTHER_STATUE);

        // A level of the first owner's no longer finishes it.
        Progress(ROOM_ENTRY, value: 5, level: 1);
        await Grain().OnLevelCompletedAsync(ROOM_ENTRY, Ct);
        await Grain(OTHER).SettleAsync(Statue(), Ct);
        await Grain(OTHER).SettleAsync(Statue(OTHER_STATUE), Ct);

        Resolution(STATUE).Should().BeNull();
        Shown()[^2].Show.State.Should().Be(ResolutionStates.NOT_STARTED);
        Shown()[^1].Show.State.Should().Be(ResolutionStates.ACHIEVED);
        Shown()[^1].Show.PlayerName.Should().Be("resolver");
    }

    [Fact]
    public async Task A_resolution_goes_with_its_furni()
    {
        await Grain().MakeAsync(Statue(), ROOM_ENTRY, Ct);

        await _world.DeleteRowAsync(STATUE, Ct);

        Resolution(STATUE).Should().BeNull();
    }

    private PlayerResolutionGrain Grain(int playerId = PLAYER, Catalog? catalog = null)
    {
        var grain = GrainHarness.Create<PlayerResolutionGrain>(_world.Fakes, _world.Db, playerId);

        GrainHarness.Replace<TimeProvider>(grain, _clock);
        GrainHarness.Replace<IAchievementCatalog>(grain, catalog ?? _catalog);

        return grain;
    }

    private static ResolutionFurniSnapshot Statue(int itemId = STATUE) =>
        new() { RoomId = ROOM, ItemId = itemId };

    private IEnumerable<T> Sent<T>() => _world.Fakes.Sent<T>();

    /// <summary>What furni were told to show, in order.</summary>
    private List<(int ItemId, ShowResolutionInteraction Show)> Shown() =>
        [
            .. _world
                .Fakes.Log.Of(nameof(IRoomGrain.InteractWithItemRemotelyAsync))
                .Select(x =>
                    (((RoomObjectId)x.Args[0]!).Value, (ShowResolutionInteraction)x.Args[1]!)
                ),
        ];

    private PlayerResolutionEntity? Resolution(int itemId)
    {
        using var db = _world.Db.CreateDbContext();

        return db.PlayerResolutions.AsNoTracking().SingleOrDefault(x => x.ItemEntityId == itemId);
    }

    private void Progress(int achievementId, long value, int level, DateTime? at = null)
    {
        using var db = _world.Db.CreateDbContext();
        var progress = db.AchievementProgress.SingleOrDefault(x =>
            x.PlayerId == PLAYER && x.AchievementId == achievementId
        );

        if (progress is null)
        {
            progress = new() { PlayerId = PLAYER, AchievementId = achievementId };
            db.AchievementProgress.Add(progress);
        }

        progress.Value = value;
        progress.EarnedLevel = level;
        progress.CompletedLevel = level;
        progress.LastLevelAtUtc = at ?? Now;
        db.SaveChanges();
    }

    private void HandOn(int itemId)
    {
        using var db = _world.Db.CreateDbContext();

        db.Furnitures.Single(x => x.Id == itemId).PlayerEntityId = OTHER;
        db.SaveChanges();
    }

    private void LoadedRooms(params int[] rooms) =>
        _world.Fakes.Handlers[nameof(IRoomDirectoryGrain.GetActiveRoomIdsAsync)] = _ =>
            Task.FromResult(rooms.Select(RoomId.Parse).ToImmutableArray());

    private static PlayerSummarySnapshot Summary(int playerId) =>
        new()
        {
            PlayerId = playerId,
            Name = playerId == PLAYER ? "resolver" : "other",
            Motto = "",
            Figure = "hd-180-1",
            Gender = AvatarGenderType.Male,
            AchievementScore = 0,
            BadgesRank = 0,
            IsOnline = true,
            CreatedAt = DateTime.UnixEpoch,
            LastUpdated = DateTime.UnixEpoch,
            RespectPoints = 0,
            RespectsLeft = 0,
            PetRespectsLeft = 0,
            RespectReplenishesLeft = 0,
        };

    private static AchievementDefinition Achievement(
        int id,
        string key,
        int unitDivisor,
        params int[] requirements
    ) =>
        new()
        {
            Id = id,
            Key = key,
            Revision = 1,
            Category = "test",
            Order = id,
            Source = "test",
            Reducer = AchievementReducer.Counter,
            UnitDivisor = unitDivisor,
            Levels =
            [
                .. requirements.Select(
                    (requirement, index) =>
                        new AchievementLevelDefinition
                        {
                            Requirement = requirement,
                            BadgeCode = $"ACH_{key}{index + 1}",
                        }
                ),
            ],
        };

    private sealed class Catalog(params AchievementDefinition[] definitions) : IAchievementCatalog
    {
        public ImmutableArray<AchievementDefinition> Current { get; } = [.. definitions];

        public IDisposable RegisterSources(IEnumerable<AchievementSourceDefinition> sources) =>
            throw new NotSupportedException();

        public Task ReloadAsync(CancellationToken ct) => Task.CompletedTask;

        public Task ImportAsync(
            ImmutableArray<AchievementDefinition> definitions,
            bool apply,
            string actor,
            string reason,
            string operationId,
            CancellationToken ct
        ) => throw new NotSupportedException();
    }
}
