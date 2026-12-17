using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Achievements.Grains;
using Turbo.Database.Entities.Achievements;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Achievements.Grains;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Messages.Outgoing.Game.Lobby;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The whole exchange behind an achievement resolution furni, with the room, the furni's logic
/// and its owner's <see cref="PlayerResolutionGrain"/> all real and telling each other: what the
/// client's packets ask through the room, and what its owner's windows and the furni show for it.
/// </summary>
public sealed class AchievementResolutionRoundTripTests : IDisposable
{
    // The room and the owner the harness gives its furni.
    private const int ROOM = 1;
    private const int PLAYER = 1;
    private const int STATUE = 90;
    private const int DEFINITION = 500;
    private const int ACHIEVEMENT = 10;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10, avatarContexts: true);
    private readonly FurnitureWorld _world = new();
    private readonly PlayerResolutionGrain _resolutions;
    private readonly IRoomFloorItem _statue;

    public AchievementResolutionRoundTripTests()
    {
        _room.Harness.State.IsPetsLoaded = true;
        _room.Harness.State.IsBotsLoaded = true;

        _world.AddPlayer(PLAYER, "resolver");
        _world.AddDefinition(DEFINITION, "ny2013_res", "achievement_resolution");
        _world.AddRoom(ROOM, PLAYER);
        _world.AddFurni(STATUE, PLAYER, DEFINITION, ROOM);
        _world.Fakes.Handlers[nameof(IRoomDirectoryGrain.GetActiveRoomIdsAsync)] = _ =>
            Task.FromResult(ImmutableArray.Create((RoomId)ROOM));
        _world.Fakes.Handlers[nameof(IPlayerGrain.GetSummaryAsync)] = _ =>
            Task.FromResult(
                new PlayerSummarySnapshot
                {
                    PlayerId = PLAYER,
                    Name = "resolver",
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
                }
            );

        _resolutions = GrainHarness.Create<PlayerResolutionGrain>(_world.Fakes, _world.Db, PLAYER);
        GrainHarness.Replace<TimeProvider>(_resolutions, _room.Clock);
        GrainHarness.Replace<IAchievementCatalog>(_resolutions, new Catalog());

        // Each side's grain factory answers with the other, real one.
        _room.Harness.Fakes.Instances[(typeof(IPlayerResolutionGrain), (long)PLAYER)] =
            _resolutions;
        _world.Fakes.Instances[(typeof(IRoomGrain), (long)ROOM)] = _room.Harness.Room;

        _statue = _room.AddFloorItem(
            STATUE,
            5,
            5,
            "achievement_resolution",
            totalStates: 4,
            createLogic: (stuff, ctx) => new FurnitureAchievementResolutionLogic(stuff, ctx)
        );
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task Opened_picked_dropped_picked_again_and_reached()
    {
        await AskAsync(new OpenResolutionInteraction { AchievementId = 0 });
        Sent<AchievementResolutionsMessageComposer>().Should().ContainSingle();
        Shown().Should().Equal("0", ResolutionFurniData.NO_BADGE, "", "");

        await AskAsync(new OpenResolutionInteraction { AchievementId = ACHIEVEMENT });
        Sent<AchievementResolutionProgressMessageComposer>().Should().ContainSingle();
        Shown()[0].Should().Be("1");

        // The client sends both, one after the other.
        await AskAsync(new ResetResolutionInteraction());
        await AskAsync(new OpenResolutionInteraction { AchievementId = 0 });
        Sent<AchievementResolutionsMessageComposer>().Should().HaveCount(2);
        Shown()[0].Should().Be("0");

        await AskAsync(new OpenResolutionInteraction { AchievementId = ACHIEVEMENT });
        Reach(level: 1);
        await _resolutions.OnLevelCompletedAsync(ACHIEVEMENT, Ct);

        Sent<AchievementResolutionCompletedMessageComposer>()
            .Should()
            .Equal(
                new AchievementResolutionCompletedMessageComposer
                {
                    FurniName = "ny2013_res",
                    BadgeCode = "ACH_RoomEntry1",
                }
            );
        Shown()
            .Should()
            .Equal(
                "2",
                "ACH_RoomEntry1",
                "resolver",
                _room.Clock.GetUtcNow().ToString(TrophyData.DATE_FORMAT)
            );
    }

    [Fact]
    public async Task Out_of_time_the_furni_finds_out_when_its_room_next_loads()
    {
        await AskAsync(new OpenResolutionInteraction { AchievementId = ACHIEVEMENT });
        _room.Clock.Advance(TimeSpan.FromDays(31));

        await _statue.Logic.OnAttachAsync(Ct);

        Shown().Should().Equal("3", ResolutionFurniData.NO_BADGE, "", "");
        Sent<AchievementResolutionCompletedMessageComposer>().Should().BeEmpty();
    }

    /// <summary>What a packet asks of the furni, through the room as the packet handler does.</summary>
    private async Task AskAsync(FurnitureInteraction interaction) =>
        (
            await _room.Harness.Room.InteractWithItemAsync(
                ActionContext.CreateForPlayer(PLAYER, ROOM),
                STATUE,
                interaction,
                Ct
            )
        )
            .Should()
            .BeTrue();

    private IEnumerable<T> Sent<T>() => _world.Fakes.Sent<T>();

    private IReadOnlyList<string> Shown() => ((IStringStuffData)_statue.Logic.StuffData).Data;

    private void Reach(int level) =>
        _world.Db.Insert(
            new AchievementProgressEntity
            {
                PlayerId = PLAYER,
                AchievementId = ACHIEVEMENT,
                Value = 5,
                EarnedLevel = level,
                CompletedLevel = level,
                LastLevelAtUtc = _room.Clock.GetUtcNow().UtcDateTime,
            }
        );

    private sealed class Catalog : IAchievementCatalog
    {
        public ImmutableArray<AchievementDefinition> Current { get; } =
        [
            new()
            {
                Id = ACHIEVEMENT,
                Key = "RoomEntry",
                Revision = 1,
                Category = "test",
                Source = "test",
                Reducer = AchievementReducer.Counter,
                Levels = [new() { Requirement = 5, BadgeCode = "ACH_RoomEntry1" }],
            },
        ];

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
