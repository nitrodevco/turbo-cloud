using System.Runtime.CompilerServices;
using FluentAssertions;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Rooms.Grains;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// How many players are in each of several rooms, in one call to the directory: what a hop asks
/// to leave out the rooms that are full.
/// </summary>
public sealed class RoomDirectoryPopulationsTests
{
    private readonly IRoomDirectoryGrain _directory = (IRoomDirectoryGrain)
        GrainHarness.Create<RoomDirectoryGrain>(new Fakes());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_room_asked_for_is_counted_and_one_nobody_is_in_is_zero()
    {
        await RoomAsync(1, players: [7, 8]);
        await RoomAsync(2, players: [9]);
        await RoomAsync(4, players: [10]);

        (await _directory.GetRoomPopulationsAsync([1, 2, 3, 1], Ct))
            .Should()
            .BeEquivalentTo(
                new Dictionary<RoomId, int>
                {
                    [1] = 2,
                    [2] = 1,
                    [3] = 0,
                }
            );
        (await _directory.GetRoomPopulationsAsync([], Ct)).Should().BeEmpty();
    }

    private async Task RoomAsync(int roomId, int[] players)
    {
        var room = (RoomInfoSnapshot)
            RuntimeHelpers.GetUninitializedObject(typeof(RoomInfoSnapshot)) with
        {
            RoomId = (RoomId)roomId,
            OwnerId = (PlayerId)1,
        };

        await _directory.UpsertActiveRoomAsync(room, Ct);

        foreach (var player in players)
            await _directory.AddPlayerToRoomAsync(player, roomId, Ct);
    }
}
