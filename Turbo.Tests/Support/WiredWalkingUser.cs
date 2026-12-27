using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Xunit;

namespace Turbo.Tests.Support;

/// <summary>
/// A user at (6,5) and a stack on (0,0) fired by a click in the middle of one of their steps: the
/// walk of the lab's walking scenarios (<c>scripts/wired-stack-lab</c>, from ctx75 on), so a test
/// can give the tiles of the recording. The test puts its boxes on (0,0), from id 2, and calls
/// <see cref="StartAsync"/>.
/// </summary>
public sealed class WiredWalkingUser
{
    public const int USER = 5;

    private const int CLICK_ME = 23;
    private const int CYCLE_MS = 500;

    private long _now = 10_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public WiredWalkingUser()
    {
        User = Room.Enter(USER, 6, 5);
        Room.AddFloorItem(CLICK_ME, 29, 23);
        Room.AddBox<WiredTriggerClickFurni>(1, 0, 0, "wf_trg_click_furni");
    }

    public WiredRoom Room { get; } = new(30, 24);

    public RoomPlayerAvatar User { get; }

    /// <summary>Saves the trigger and has the room take up the stack.</summary>
    public async Task StartAsync()
    {
        (
            await Room.SaveAsync<UpdateTriggerMessage>(
                1,
                stuffIds: [CLICK_ME],
                furniSources:
                [
                    [WiredFurniSourceType.SelectedItems],
                ]
            )
        )
            .Should()
            .BeTrue();

        await Room
            .Harness.Module<RoomWiredSystem>()
            .OnRoomEventAsync(
                new RoomWiredStackChangedEvent
                {
                    RoomId = 1,
                    CausedBy = ActionContext.CreateForSystem(1),
                    StackIds = [Room.Map.ToIdx(0, 0)],
                },
                Ct
            );
        await CycleAsync();
    }

    /// <summary>Walks to a goal, up to the step onto a tile.</summary>
    public async Task WalkToStepAsync((int X, int Y) goal, (int X, int Y) onto)
    {
        (await Room.Harness.Module<RoomAvatarModule>().WalkAvatarToAsync(User, goal.X, goal.Y, Ct))
            .Should()
            .BeTrue();

        for (var i = 0; i < 30 && User.NextTileId != Room.Map.ToIdx(onto.X, onto.Y); i++)
            await CycleAsync();

        User.NextTileId.Should().Be(Room.Map.ToIdx(onto.X, onto.Y));
    }

    /// <summary>Clicks a part of a cycle into the step, and runs what the click fires.</summary>
    public async Task ClickAsync()
    {
        await Room.FloorItem(CLICK_ME)
            .Logic.OnClickAsync(ActionContext.CreateForPlayer((PlayerId)105, (RoomId)1), 0, Ct);
        await Room
            .Harness.Module<RoomWiredSystem>()
            .ProcessWiredAsync(_now + 150, dormant: false, Ct);
    }

    /// <summary>One cycle of the avatars, and wired after it.</summary>
    private async Task CycleAsync()
    {
        _now += CYCLE_MS;
        await Room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
        await Room.Harness.Module<RoomWiredSystem>().ProcessWiredAsync(_now, dormant: false, Ct);
    }

    /// <summary>What the next cycle tells of the user: their tile, and the one they step onto.</summary>
    public async Task<string> NextUpdateAsync()
    {
        var before = Room.Harness.Fakes.AvatarUpdates().Count;

        await CycleAsync();

        var update = Room
            .Harness.Fakes.AvatarUpdates()
            .Skip(before)
            .SelectMany(x => x)
            .Single(x => x.ObjectId == USER);
        var step = update.Status.Split('/').FirstOrDefault(x => x.StartsWith("mv "));

        return $"{update.X},{update.Y}"
            + (step is null ? "" : ">" + string.Join(',', step[3..].Split(',').Take(2)));
    }

    /// <summary>Lets the walk run out, and says where it should have ended.</summary>
    public async Task ShouldEndUpAsync((int X, int Y) tile)
    {
        for (var i = 0; i < 30; i++)
            await CycleAsync();

        (User.X, User.Y).Should().Be(tile);
        User.IsWalking.Should().BeFalse();
    }

    /// <summary>The user moves of every WiredMovements so far: from, to and how.</summary>
    public IEnumerable<string> Moves() =>
        Room
            .Harness.Fakes.SentToRoom<WiredMovementsMessageComposer>()
            .SelectMany(x => x.Users)
            .Select(x => $"{x.SourceX},{x.SourceY}>{x.TargetX},{x.TargetY} {x.MoveType}");
}
