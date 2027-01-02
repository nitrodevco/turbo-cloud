using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Turbo.Database.Entities.Room;
using Turbo.Messages.Registry;
using Turbo.PacketHandlers.Room.Action;
using Turbo.Primitives.Messages.Incoming.Room.Action;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Rooms.Grains.Modules;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// <c>RemoveRights</c> names the players whose rights go, as many as its packet holds (half a
/// million). Each was a call to the room of its own, and the room asked other grains what that
/// player may do before it looked at who was asking, so one packet from anybody kept a room, and
/// what it asks, busy for minutes.
/// </summary>
public sealed class RemoveRightsTests : IDisposable
{
    private const int ROOM = 1;
    private const int OWNER = 1;
    private const int STRANGER = 4;
    private const int HOLDER = 5;
    private const int OTHER_HOLDER = 6;
    private const int NOBODY = 1000;

    private readonly FurnitureWorld _world = new();
    private readonly LiveRoomHarness _room = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public RemoveRightsTests()
    {
        foreach (var id in new[] { OWNER, STRANGER, HOLDER, OTHER_HOLDER })
            _world.AddPlayer(id, "player" + id);

        _world.AddRoom(ROOM, OWNER);

        foreach (var id in new[] { HOLDER, OTHER_HOLDER })
            _world.Db.Insert(
                new RoomRightEntity
                {
                    Id = id,
                    RoomEntityId = ROOM,
                    PlayerEntityId = id,
                }
            );

        _room.Module<RoomSecurityModule>().UseDatabase(_world.Db);
        _room.Fakes.Instances[(typeof(IRoomGrain), (long)ROOM)] = _room.Room;
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_owner_takes_the_named_players_rights_and_nobody_elses()
    {
        await RemoveAsync(OWNER, [HOLDER, HOLDER]);

        (await HoldersAsync()).Should().Equal(OTHER_HOLDER);
        _room.State.PlayerIdsWithRights.Should().Equal((PlayerId)OTHER_HOLDER);
    }

    [Fact]
    public async Task Nothing_is_asked_about_a_named_player_who_has_no_rights()
    {
        await RemoveAsync(OWNER, [.. Enumerable.Range(NOBODY, 500), HOLDER]);

        (await HoldersAsync()).Should().Equal(OTHER_HOLDER);
        _room
            .Fakes.Log.Calls.Should()
            .NotContain(x => x.Key is long && (long)x.Key >= NOBODY, "they have none to take");
    }

    [Fact]
    public async Task A_stranger_takes_no_rights_and_has_nothing_asked_about_those_they_name()
    {
        await RemoveAsync(STRANGER, [HOLDER, .. Enumerable.Range(NOBODY, 500)]);

        (await HoldersAsync()).Should().Equal(HOLDER, OTHER_HOLDER);
        _room
            .Fakes.Log.Calls.Should()
            .NotContain(x => x.Key is long && ((long)x.Key >= NOBODY || (long)x.Key == HOLDER));
    }

    // What the client sends, through the packet's handler.
    private async Task RemoveAsync(int playerId, int[] players) =>
        await new RemoveRightsMessageHandler(_room.Fakes.Create<IGrainFactory>()).HandleAsync(
            new RemoveRightsMessage { PlayerIds = [.. players.Select(x => (PlayerId)x)] },
            new MessageContext(_room.Fakes.Create<ISessionContext>(), playerId, ROOM),
            Ct
        );

    private async Task<List<int>> HoldersAsync()
    {
        await using var db = await _world.Db.CreateDbContextAsync(Ct);

        return await db
            .RoomRights.AsNoTracking()
            .OrderBy(x => x.PlayerEntityId)
            .Select(x => x.PlayerEntityId)
            .ToListAsync(Ct);
    }
}
