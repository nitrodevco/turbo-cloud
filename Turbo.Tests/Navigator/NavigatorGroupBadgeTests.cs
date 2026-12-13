using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Navigator;
using Turbo.Navigator.Configuration;
using Turbo.Players.Configuration;
using Turbo.Players.Policies;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Snapshots.Navigator;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Rooms.Configuration;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Navigator;

/// <summary>
/// A group's homeroom shows the group's badge on its navigator card whether or not anybody is in
/// it. A room that is not loaded is listed from its row, which does not hold the group, so the
/// navigator asks the guild directory for the groups of what it is about to send.
/// </summary>
public sealed class NavigatorGroupBadgeTests
{
    private const int PLAYER = 1;
    private const int LOADED_ROOM = 9;
    private const int UNLOADED_ROOM = 40;
    private const int ORDINARY_ROOM = 41;

    private readonly Fakes _fakes = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public NavigatorGroupBadgeTests()
    {
        // The loaded room already names its group, as the room grain resolved it.
        var loaded = RoomActiveSnapshot.From(
            Room(LOADED_ROOM) with
            {
                Guild = Guild(LOADED_ROOM, "loaded"),
            },
            population: 1
        );

        _fakes.Handlers["GetListingViewAsync"] = _ =>
            Task.FromResult(
                new RoomListingViewSnapshot
                {
                    ActiveRooms = [loaded],
                    Epoch = Guid.Empty,
                    Sequence = 0,
                    ChangedKeys = [],
                    IsReset = false,
                }
            );
        _fakes.Handlers["GetSnapshotAsync"] = _ =>
            Task.FromResult(
                new PlayerNavigatorSnapshot
                {
                    FavouriteRoomIds = [],
                    SavedSearches = [],
                    CollapsedSearchCodes = [],
                    ViewModes = ImmutableDictionary<string, NavigatorViewModeType>.Empty,
                }
            );
        _fakes.Handlers["GetGuildBaseRoomIdsAsync"] = _ =>
            Task.FromResult<ImmutableArray<RoomId>>([LOADED_ROOM, UNLOADED_ROOM, ORDINARY_ROOM]);

        // The provider answers from the room rows: no group on either.
        _fakes.Handlers["GetRoomsByIdsAsync"] = _ =>
            Task.FromResult(
                new List<RoomInfoSnapshot> { Room(UNLOADED_ROOM), Room(ORDINARY_ROOM) }
            );
        _fakes.Handlers["GetGuildsOfRoomsAsync"] = call =>
            Task.FromResult<ImmutableArray<GuildSummarySnapshot>>([
                .. ((ImmutableArray<RoomId>)call.Args[0]!)
                    .Where(x => x.Value == UNLOADED_ROOM)
                    .Select(x => Guild(x.Value, "unloaded")),
            ]);
    }

    [Fact]
    public async Task a_homeroom_nobody_is_in_is_listed_with_its_group()
    {
        var block = Assert.Single(await Service().SearchAsync(PLAYER, "groups", string.Empty, Ct));

        block
            .Results.Select(x => (x.RoomId.Value, x.Guild?.Name))
            .Should()
            .Equal((LOADED_ROOM, "loaded"), (UNLOADED_ROOM, "unloaded"), (ORDINARY_ROOM, null));
    }

    [Fact]
    public async Task the_directory_is_asked_once_and_only_for_rooms_that_name_no_group()
    {
        await Service().SearchAsync(PLAYER, "groups", string.Empty, Ct);

        ((ImmutableArray<RoomId>)_fakes.Log.Of("GetGuildsOfRoomsAsync").Single().Args[0]!)
            .Select(x => x.Value)
            .Should()
            .BeEquivalentTo([UNLOADED_ROOM, ORDINARY_ROOM]);
    }

    [Fact]
    public async Task the_legacy_search_lists_it_with_its_group_too()
    {
        var rooms = await Service()
            .SearchRoomsAsync(PLAYER, NavigatorSearchType.GuildBases, string.Empty, Ct);

        rooms.Single(x => x.RoomId.Value == UNLOADED_ROOM).Guild!.Name.Should().Be("unloaded");
    }

    [Fact]
    public async Task a_directory_that_fails_costs_the_badge_and_not_the_search()
    {
        _fakes.Handlers["GetGuildsOfRoomsAsync"] = _ =>
            Task.FromException<ImmutableArray<GuildSummarySnapshot>>(
                new InvalidOperationException("directory down")
            );

        var block = Assert.Single(await Service().SearchAsync(PLAYER, "groups", string.Empty, Ct));

        block
            .Results.Select(x => (x.RoomId.Value, x.Guild?.Name))
            .Should()
            .Equal((LOADED_ROOM, "loaded"), (UNLOADED_ROOM, null), (ORDINARY_ROOM, null));
    }

    private NavigatorService Service() =>
        new(
            NullLogger<INavigatorService>.Instance,
            _fakes.Create<INavigatorProvider>(),
            _fakes.Create<IGrainFactory>(),
            Options.Create(new NavigatorConfig()),
            Options.Create(new RoomConfig()),
            Options.Create(new PlayerNavigatorConfig()),
            _fakes.Create<IPermissionRegistryProvider>(),
            _fakes.Create<IWordFilter>(),
            GamePolicies.None
        );

    private static RoomInfoSnapshot Room(int roomId) =>
        Uninitialized<RoomInfoSnapshot>() with
        {
            RoomId = roomId,
            Name = $"room {roomId}",
            OwnerId = PLAYER,
            DoorMode = RoomDoorModeType.Open,
            Tags = [],
        };

    private static GuildSummarySnapshot Guild(int roomId, string name) =>
        Uninitialized<GuildSummarySnapshot>() with
        {
            GuildId = roomId + 100,
            Name = name,
            BadgeCode = "b01011",
            RoomId = roomId,
        };

    private static T Uninitialized<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
}
