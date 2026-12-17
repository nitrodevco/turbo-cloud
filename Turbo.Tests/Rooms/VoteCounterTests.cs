using FluentAssertions;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The Vote Counter (<c>vote_count_add</c>, "Sums up all number signs in the room"): a use opens
/// a count (its lamp green, state 1) from zero and the next closes it. While it is open the first
/// number each user and bot holds up is added to the total the client draws
/// (<c>VoteResultStuffData</c>).
/// </summary>
public sealed class VoteCounterTests
{
    private const int COUNTER = 90;
    private const int ANN = 1;
    private const int BEN = 2;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10);

    public VoteCounterTests()
    {
        _room.Enter(ANN, 2, 2);
        _room.Enter(BEN, 3, 2);
    }

    [Fact]
    public async Task It_adds_up_the_numbers_held_up_while_it_is_open()
    {
        AddCounter();

        await UseAsync();
        await SignAsync(ANN, 7);
        await SignAsync(BEN, 10);

        Shown().Should().Equal(("1", 0), ("1", 7), ("1", 17));
    }

    [Fact]
    public async Task Everyone_votes_once_a_count()
    {
        AddCounter();

        await UseAsync();
        await SignAsync(ANN, 7);
        await SignAsync(ANN, 9);

        Shown().Should().Equal(("1", 0), ("1", 7));
    }

    // Signs 11 to 17 are pictures (a heart, a skull) and no vote: a number may still follow.
    [Theory]
    [InlineData(11)]
    [InlineData(17)]
    public async Task A_picture_sign_is_no_vote(int picture)
    {
        AddCounter();

        await UseAsync();
        await SignAsync(ANN, picture);
        await SignAsync(ANN, 3);

        Shown().Should().Equal(("1", 0), ("1", 3));
    }

    [Fact]
    public async Task Zero_is_a_vote()
    {
        AddCounter();

        await UseAsync();
        await SignAsync(ANN, 0);
        await SignAsync(ANN, 9);

        Total().Should().Be(0);
    }

    [Fact]
    public async Task Closed_it_keeps_its_total_and_counts_nothing()
    {
        AddCounter();

        await SignAsync(ANN, 4);
        await UseAsync();
        await SignAsync(ANN, 7);
        await UseAsync();
        await SignAsync(BEN, 5);

        Shown().Should().Equal(("1", 0), ("1", 7), ("0", 7));
    }

    [Fact]
    public async Task Opened_again_it_starts_from_zero_and_takes_a_vote_from_everyone_again()
    {
        AddCounter();

        await UseAsync();
        await SignAsync(ANN, 7);
        await UseAsync();
        await UseAsync();
        await SignAsync(ANN, 2);

        Shown().TakeLast(2).Should().Equal(("1", 0), ("1", 2));
    }

    [Fact]
    public async Task A_bots_sign_counts()
    {
        AddCounter();
        var bot = new RoomWalks(_room).AddBot(4, 4);

        await UseAsync();
        await _room.Harness.Module<RoomAvatarModule>().SetAvatarSignAsync(bot.ObjectId, 6, Ct);
        await SignAsync(ANN, 1);

        Total().Should().Be(7);
    }

    // Coming back in makes a player another avatar, not another voter.
    [Fact]
    public async Task Leaving_and_coming_back_gives_no_second_vote()
    {
        AddCounter();

        await UseAsync();
        await SignAsync(ANN, 7);
        await _room.Harness.Room.RemoveAvatarFromPlayerAsync(_room.ContextFor(ANN), 100 + ANN, Ct);
        _room.Enter(objectId: 9, 2, 2, playerId: 100 + ANN);
        await SignAsync(9, 5);

        Total().Should().Be(7);
    }

    [Fact]
    public async Task Every_open_counter_in_the_room_counts()
    {
        AddCounter();
        AddCounter(COUNTER + 1, x: 7);
        AddCounter(COUNTER + 2, x: 8);

        await UseAsync();
        await UseAsync(COUNTER + 1);
        await SignAsync(ANN, 7);

        Total().Should().Be(7);
        Total(COUNTER + 1).Should().Be(7);
        Total(COUNTER + 2).Should().Be(0);
    }

    [Fact]
    public async Task Its_state_and_total_are_stored_with_it()
    {
        var item = AddCounter();

        await UseAsync();
        await SignAsync(ANN, 7);

        var stored = item.ExtraData.GetJsonString();
        var logic = (FurnitureVoteCounterLogic)AddCounter(COUNTER + 1, x: 7, stored).Logic;

        logic.GetState().Should().Be(1);
        Total(COUNTER + 1).Should().Be(7);
    }

    private IRoomFloorItem AddCounter(int id = COUNTER, int x = 5, string? extraData = null) =>
        _room.AddFloorItem(
            id,
            x,
            5,
            FurnitureVoteCounterLogic.LOGIC_NAME,
            extraData: extraData,
            createLogic: (stuff, ctx) => new FurnitureVoteCounterLogic(stuff, ctx)
        );

    private Task<bool> UseAsync(int item = COUNTER) =>
        _room.Harness.Room.UseItemByIdAsync(_room.ContextFor(ANN), item, 0, Ct);

    private Task<bool> SignAsync(int avatar, int sign) =>
        _room.Harness.Room.SetAvatarSignAsync(_room.ContextFor(avatar), sign, Ct);

    private int Total(int item = COUNTER) =>
        ((IVoteStuffData)_room.FloorItem(item).Logic.StuffData).Result;

    private IEnumerable<(string State, int Total)> Shown(int item = COUNTER) =>
        _room
            .Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>()
            .Where(x => x.ObjectId == item)
            .Select(x => (VoteStuffSnapshot)x.StuffData)
            .Select(x => (x.Data, x.Result));
}
