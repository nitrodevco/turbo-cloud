using FluentAssertions;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The Costume Gate (<c>costume_gate</c>, "Only Habbos wearing a costume can enter"): a player
/// wearing an effect of theirs that is a costume walks through, and it opens for them (state 1)
/// and shuts behind them. Anyone else's walk stops in front of it without a word, since the client
/// has no window for it.
/// </summary>
public sealed class CostumeGateTests
{
    private const int GATE = 90;
    private const int AVATAR = 1;
    private const int PLAYER = 100 + AVATAR;
    private const int COSTUME = 120;
    private const int OTHER_EFFECT = 9;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10, avatarContexts: true);
    private readonly RoomWalks _walks;

    public CostumeGateTests()
    {
        _walks = new(_room);
        _room.AddFloorItem(
            GATE,
            5,
            5,
            FurnitureCostumeGateLogic.LOGIC_NAME,
            usagePolicy: FurnitureUsageType.Nobody,
            createLogic: (stuff, ctx) => new FurnitureCostumeGateLogic(stuff, ctx)
        );
        // Walls either side of it: the one short way from 6,5 to 4,5 is through it.
        _room.AddFloorItem(91, 5, 4, canWalk: false);
        _room.AddFloorItem(92, 5, 6, canWalk: false);
    }

    [Fact]
    public async Task A_player_in_costume_walks_through_and_it_shuts_behind_them()
    {
        var avatar = _room.Enter(AVATAR, 6, 5);
        await PutOnAsync(avatar, COSTUME, isCostume: true);

        var path = await _walks.WalkAsync(avatar, 4, 5);

        path.Distinct().Should().Equal((6, 5), (5, 5), (4, 5));
        StatesShown().Should().Equal("1", "0");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Without_one_a_player_is_stopped_in_silence_even_the_rooms_owner(bool ownsRoom)
    {
        var avatar = _room.Enter(AVATAR, 6, 5);

        if (ownsRoom)
            _room.Harness.State.RoomSnapshot = _room.Harness.State.RoomSnapshot with
            {
                OwnerId = (PlayerId)PLAYER,
            };

        await ShouldStopAsync(avatar);
    }

    [Fact]
    public async Task An_effect_of_theirs_that_is_no_costume_does_not_do()
    {
        var avatar = _room.Enter(AVATAR, 6, 5);
        await PutOnAsync(avatar, OTHER_EFFECT, isCostume: false);

        await ShouldStopAsync(avatar);
    }

    [Fact]
    public async Task A_costume_taken_off_or_changed_for_another_effect_no_longer_does()
    {
        var avatar = _room.Enter(AVATAR, 6, 5);
        await PutOnAsync(avatar, COSTUME, isCostume: true);
        await _room.Harness.Room.ClearPlayerEffectIfAsync(_room.ContextFor(avatar), [COSTUME], Ct);

        await ShouldStopAsync(avatar);

        await PutOnAsync(avatar, COSTUME, isCostume: true);
        await PutOnAsync(avatar, OTHER_EFFECT, isCostume: false);

        await ShouldStopAsync(avatar);
    }

    // A ride or a game team puts the hotel's effect over the player's own: they wear no costume.
    [Fact]
    public async Task An_effect_the_hotel_puts_on_them_does_not_do()
    {
        var avatar = _room.Enter(AVATAR, 6, 5);
        await PutOnAsync(avatar, COSTUME, isCostume: true);
        await _room.Harness.Room.SetAvatarEffectAsync(_room.ContextFor(avatar), 33, Ct);

        await ShouldStopAsync(avatar);
    }

    [Fact]
    public async Task A_pet_and_a_bot_do_not_pass()
    {
        await ShouldStopAsync(_walks.AddPet(6, 5));
        await ShouldStopAsync(_walks.AddBot(7, 5), from: (7, 5));
    }

    private async Task ShouldStopAsync(IRoomAvatar avatar, (int X, int Y)? from = null)
    {
        var path = await _walks.WalkAsync(avatar, 4, 5);

        path.Should().OnlyContain(tile => tile.X > 5);
        path[0].Should().Be(from ?? (6, 5));
        avatar.IsWalking.Should().BeFalse();
        StatesShown().Should().BeEmpty();
        _room.Harness.Fakes.Sent<CustomUserNotificationMessageComposer>().Should().BeEmpty();
    }

    private Task PutOnAsync(RoomPlayerAvatar avatar, int effectId, bool isCostume) =>
        _room.Harness.Room.SetPlayerEffectAsync(
            _room.ContextFor(avatar),
            effectId,
            isCostume,
            [COSTUME, OTHER_EFFECT],
            Ct
        );

    private IEnumerable<string> StatesShown() =>
        _room
            .Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>()
            .Where(x => x.ObjectId == GATE)
            .Select(x => ((LegacyStuffSnapshot)x.StuffData).Data);
}
