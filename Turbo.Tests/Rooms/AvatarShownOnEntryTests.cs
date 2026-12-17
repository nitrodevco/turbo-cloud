using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots.Avatars;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Whoever enters is shown everyone as they are, also what the room was told of in a packet of
/// its own rather than in a <c>UserUpdate</c>. The avatar kept a copy of itself from the last
/// entry or tick, and such a change left the copy as it was: a sleeper was awake to whoever
/// walked in, and a player wore the look, name or group they had before, until they next moved.
/// </summary>
public sealed class AvatarShownOnEntryTests
{
    private const int AVATAR = 1;
    private const int PLAYER = 101;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AvatarShownOnEntryTests() => _room.Enter(AVATAR, 3, 3, name: "before");

    [Fact]
    public async Task Someone_asleep_is_shown_asleep_and_awake_again_once_they_woke()
    {
        await SettleAsync();

        await _room.Harness.Room.SetAvatarExpressionAsync(
            ActionContext.CreateForPlayer((PlayerId)PLAYER, (RoomId)1),
            AvatarExpressionType.Idle,
            Ct
        );
        (await ShownAsync()).IsIdle.Should().BeTrue();

        _room.Harness.Room.AvatarModule.TouchAvatar((PlayerId)PLAYER, _room.Harness.NowMs());
        (await ShownAsync()).IsIdle.Should().BeFalse();

        await ToldOnceAsync();
    }

    [Fact]
    public async Task A_football_kit_is_shown_until_it_is_taken_off()
    {
        await SettleAsync();

        _room.Harness.Room.AvatarModule.DressPlayerInRoom((PlayerId)PLAYER, "ch-210-66");
        (await ShownAsync()).Figure.Should().Be("ch-210-66");

        _room.Harness.Room.AvatarModule.DressPlayerInRoom((PlayerId)PLAYER, null);
        (await ShownAsync()).Figure.Should().NotBe("ch-210-66");

        await ToldOnceAsync();
    }

    [Fact]
    public async Task A_new_name_motto_and_look_are_shown()
    {
        await SettleAsync();

        await _room.Harness.Room.AvatarModule.UpdateAvatarWithPlayerAsync(
            new PlayerSummarySnapshot
            {
                PlayerId = (PlayerId)PLAYER,
                Name = "after",
                Motto = "new motto",
                Figure = "hd-190-1",
                Gender = AvatarGenderType.Female,
                AchievementScore = 456,
                BadgesRank = 0,
                IsOnline = true,
                CreatedAt = DateTime.UnixEpoch,
                LastUpdated = DateTime.UnixEpoch,
                RespectPoints = 0,
                RespectsLeft = 0,
                PetRespectsLeft = 0,
                RespectReplenishesLeft = 0,
            },
            Ct
        );

        var shown = await ShownAsync();

        shown.Name.Should().Be("after");
        shown.Motto.Should().Be("new motto");
        shown.Figure.Should().Be("hd-190-1");
        shown.Gender.Should().Be(AvatarGenderType.Female);
        shown.ActivityPoints.Should().Be(456);

        await ToldOnceAsync();
    }

    [Fact]
    public async Task A_group_worn_since_they_came_in_is_shown()
    {
        await SettleAsync();

        await _room.Harness.Room.SetPlayerFavouriteGuildAsync(
            (PlayerId)PLAYER,
            7,
            WornGuildStatus.Member,
            "Builders",
            OutboundHold.None,
            Ct
        );

        var shown = await ShownAsync();

        shown.GroupId.Should().Be(7);
        shown.GroupStatus.Should().Be(WornGuildStatus.Member);
        shown.GroupName.Should().Be("Builders");

        await ToldOnceAsync();
    }

    /// <summary>The avatar as a player entering now is sent it.</summary>
    private async Task<RoomPlayerAvatarSnapshot> ShownAsync() =>
        (await _room.Harness.Room.GetEntryViewAsync((PlayerId)42, Ct))
            .Avatars.Should()
            .ContainSingle()
            .Which.Should()
            .BeOfType<RoomPlayerAvatarSnapshot>()
            .Subject;

    /// <summary>Someone has entered and the tick has run, so the avatar has nothing left to say.</summary>
    private async Task SettleAsync()
    {
        await ShownAsync();
        await TickAsync();
        await TickAsync();
    }

    /// <summary>The change went to the room in its own packet: the tick does not say it again.</summary>
    private async Task ToldOnceAsync()
    {
        var before = Updates();

        await TickAsync();

        Updates().Should().Be(before);
    }

    private Task TickAsync()
    {
        _room.Harness.Clock.AdvanceMs(500);

        return _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_room.Harness.NowMs(), Ct);
    }

    private int Updates() =>
        _room
            .Harness.Fakes.RoomPublishes()
            .SelectMany(x => x.Composers)
            .OfType<UserUpdateMessageComposer>()
            .Count();
}
