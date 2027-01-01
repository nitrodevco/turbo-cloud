using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Furniture;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A reward box keeps who claimed what on itself, so a prize given once per user stays given.
/// The prize is written at once by its own grain; the claim waited for the room's next
/// hand-over, so a crash in between kept the prize and let the box give it again.
/// </summary>
public sealed class WiredGiveRewardClaimTests
{
    private const int PLAYER_INDEX = 5;
    private const int BOX = 2;

    private readonly WiredRoom _room = new(8, 8);
    private readonly WiredActionGiveReward _action;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public WiredGiveRewardClaimTests()
    {
        _room.Enter(PLAYER_INDEX, 1, 1);
        _action = _room.AddBox<WiredActionGiveReward>(BOX, 0, 0, "wf_act_give_reward");
    }

    [Fact]
    public async Task The_claim_is_written_before_the_prize_is_given()
    {
        _room.Harness.Fakes.Handlers["GiveBadgeAsync"] = _ => Task.FromResult(true);
        await SaveOncePerUserAsync();

        await ExecuteAsync();

        var calls = _room.Harness.Fakes.Log.Calls.ToList();
        var claimed = calls.FindIndex(x =>
            x.Method == "EnqueueDirtyItemAsync"
            && x.Args[1] is RoomItemSnapshot item
            && item.ObjectId == (RoomObjectId)BOX
            && item.ExtraData.Contains("wired_rewards")
        );
        var flushed = calls.FindIndex(x => x.Method == "FlushNowAsync");
        var granted = calls.FindIndex(x => x.Method == "GiveBadgeAsync");

        claimed.Should().BeGreaterThanOrEqualTo(0, "the claim is handed over at once");
        flushed.Should().BeGreaterThan(claimed);
        granted.Should().BeGreaterThan(flushed, "the claim is written before the prize");
    }

    [Fact]
    public async Task A_prize_that_was_not_given_is_not_counted_as_claimed()
    {
        _room.Harness.Fakes.Handlers["GiveBadgeAsync"] = _ => Task.FromResult(false);
        await SaveOncePerUserAsync();

        await ExecuteAsync();
        await ExecuteAsync();

        _room.Harness.Fakes.Log.Calls.Count(x => x.Method == "GiveBadgeAsync").Should().Be(2);
    }

    /// <summary>
    /// The result was awaited before the claim was taken back, so a message that failed left the
    /// user with a claim and no prize, and the users after them with nothing.
    /// </summary>
    [Fact]
    public async Task A_result_that_cannot_be_sent_keeps_no_claim_and_stops_no_other_user()
    {
        const int OTHER_INDEX = 6;

        _room.Enter(OTHER_INDEX, 2, 1);
        _room.Harness.Fakes.Handlers["GiveBadgeAsync"] = _ => Task.FromResult(false);
        _room.Harness.Fakes.Handlers["SendComposerAsync"] = _ =>
            Task.FromException(new TimeoutException());
        await SaveOncePerUserAsync();

        await ExecuteAsync(PLAYER_INDEX, OTHER_INDEX);
        await ExecuteAsync(PLAYER_INDEX, OTHER_INDEX);

        _room.Harness.Fakes.Log.Calls.Count(x => x.Method == "GiveBadgeAsync").Should().Be(4);
    }

    [Fact]
    public async Task A_prize_naming_furniture_the_hotel_lacks_is_refused_with_the_names()
    {
        var known = _room.FloorItem(BOX).Definition;
        _room.Harness.Fakes.Handlers["TryGetDefinitionByName"] = call =>
            (string)call.Args[0]! == "throne" ? known : null;

        var refused = await _room.SaveWithResultAsync<UpdateActionMessage>(
            BOX,
            intParams: [(int)WiredRewardIntervalType.Once, 0, 0, 1],
            stringParam: "1,throne,50;1,no_such_chair,25;0,ACH_Test1,25;1,nope,0"
        );

        refused.IsSaved.Should().BeFalse();
        refused.ErrorKey.Should().Be("wiredfurni.error.invalid_reward_products");
        refused.Parameters.Should().Equal(("products", "no_such_chair, nope"));
        (
            await _room.SaveAsync<UpdateActionMessage>(
                BOX,
                intParams: [(int)WiredRewardIntervalType.Once, 0, 0, 1],
                stringParam: "1,throne,50;0,ACH_Test1,50"
            )
        )
            .Should()
            .BeTrue();
    }

    private async Task SaveOncePerUserAsync() =>
        (
            await _room.SaveAsync<UpdateActionMessage>(
                BOX,
                intParams: [(int)WiredRewardIntervalType.Once, 0, 0, 1],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                stringParam: "0,ACH_Test1,100"
            )
        )
            .Should()
            .BeTrue();

    private Task<bool> ExecuteAsync() => ExecuteAsync(PLAYER_INDEX);

    private Task<bool> ExecuteAsync(params int[] users)
    {
        var ctx = new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct };

        foreach (var user in users)
            ctx.Selected.SelectedAvatarIds.Add(user);

        return _action.ExecuteAsync(ctx, Ct);
    }
}
