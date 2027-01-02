using FluentAssertions;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Rooms.Grains.Modules;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The avatar menu's actions as Habbo answers them (hhus, 2026-10-12): waving while dancing
/// stops the dance first (Dance 0, then the wave), and Sit sits at 0.55 ("sit 0.55").
/// </summary>
public sealed class AvatarActionsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_wave_stops_a_dance()
    {
        var room = new WiredRoom(6, 6);
        var avatar = room.Enter(1, 2, 2);
        var avatars = room.Harness.Module<RoomAvatarModule>();

        await avatars.SetAvatarDanceAsync(avatar.ObjectId, AvatarDanceType.Dance, Ct);
        await avatars.SetAvatarExpressionAsync(avatar.ObjectId, AvatarExpressionType.Wave, Ct);

        avatar.DanceType.Should().Be(AvatarDanceType.None);
    }

    [Fact]
    public async Task Sitting_down_on_the_floor_sits_at_habbos_height()
    {
        var room = new WiredRoom(6, 6);
        var avatar = room.Enter(1, 2, 2);

        await room
            .Harness.Module<RoomAvatarModule>()
            .SetAvatarPostureAsync(avatar.ObjectId, AvatarPostureType.Sit, Ct);

        avatar.Statuses[AvatarStatusType.Sit].Should().Be("0.55 1");
    }

    /// <summary>
    /// The sit status's last token is the client's <c>canStandUp</c>: 1 on the floor, which shows
    /// the own avatar menu's Stand button (Flash <c>OwnAvatarMenuView.as:205</c>) and lets build
    /// 116 drag the sitter round, and 0 on a seat, as Habbo writes it ("/sit 1.2 0/" on a seat).
    /// Turbo wrote the height alone, so no one sitting on the floor could stand up but by walking.
    /// </summary>
    [Fact]
    public async Task A_floor_sitter_may_stand_up_and_a_seated_one_may_not()
    {
        var room = new WiredRoom(6, 6);
        room.AddFloorItem(10, 4, 4, canWalk: false, canSit: true);
        var onFloor = room.Enter(1, 2, 2);
        var onSeat = room.Enter(2, 4, 4);

        await room
            .Harness.Module<RoomAvatarModule>()
            .SetAvatarPostureAsync(onFloor.ObjectId, AvatarPostureType.Sit, Ct);
        await room.Map.InvokeAvatarAsync(onSeat, Ct);

        onFloor.GetSnapshot().Status.Should().Contain("/sit 0.55 1/");
        onSeat.GetSnapshot().Status.Should().MatchRegex("/sit [0-9.]+ 0/");
    }

    /// <summary>
    /// The client writes the "6666... 7777..." bubble itself when told type 67 (AS3
    /// <c>ChatBubbleFactory.SPECIAL_SYSTEM_TYPE_EXPRESSION_67</c>); Turbo never told it.
    /// </summary>
    [Theory]
    [InlineData(AvatarExpressionType.Expression67, 1)]
    [InlineData(AvatarExpressionType.Wave, 0)]
    [InlineData(AvatarExpressionType.Jump, 0)]
    public async Task Only_the_67_gesture_comes_with_its_bubble(
        AvatarExpressionType expression,
        int bubbles
    )
    {
        var room = new WiredRoom(6, 6);
        var avatar = room.Enter(1, 2, 2);

        await room.Harness.Room.SetAvatarExpressionAsync(room.ContextFor(avatar), expression, Ct);

        room.Harness.Fakes.SentToRoom<ExpressionMessageComposer>()
            .Should()
            .ContainSingle()
            .Which.ExpressionType.Should()
            .Be(expression);
        room.Harness.Fakes.SentToRoom<SpecialSystemChatMessageComposer>()
            .Select(x => (x.ObjectId, x.ChatType))
            .Should()
            .Equal(
                Enumerable.Repeat((avatar.ObjectId, SpecialSystemChatType.Expression67), bubbles)
            );
    }

    [Fact]
    public void The_special_chat_is_written_as_the_client_reads_it()
    {
        var packet = PacketHarness.Encode(
            new SpecialSystemChatMessageComposer
            {
                ObjectId = 4,
                ChatType = SpecialSystemChatType.Expression67,
            }
        );

        packet.PopInt().Should().Be(4);
        packet.PopInt().Should().Be(67);
        packet.End.Should().BeTrue();
    }

    /// <summary>
    /// Five seconds after an item is taken the client runs the pose by itself and undoes one it is
    /// sent, so the item is carried anew first; the client never ends one it was sent before that.
    /// </summary>
    [Fact]
    public async Task A_sip_is_carried_anew_shown_and_ended_a_second_later()
    {
        const int DRINK = 5;
        var room = new WiredRoom(6, 6);
        var avatar = room.Enter(1, 2, 2);
        await room.Harness.Module<RoomAvatarModule>().SetHandItemAsync(avatar, DRINK, Ct);

        (await room.Harness.Room.UseHandItemAsync(room.ContextFor(avatar), Ct)).Should().BeTrue();

        Uses(room).Should().Equal(DRINK);
        room.Harness.Fakes.SentToRoom<CarryObjectMessageComposer>()
            .Select(x => x.ItemType)
            .Should()
            .Equal(DRINK, DRINK);

        await TickAsync(room, 500);
        Uses(room).Should().Equal(DRINK);

        await TickAsync(room, 500);
        await TickAsync(room, 500);
        Uses(room).Should().Equal(DRINK, 0);
        avatar.HandItemId.Should().Be(DRINK);
    }

    /// <summary>The client has no use pose above 999 and would draw the first drink instead.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public async Task An_empty_hand_and_a_thing_only_held_are_not_used(int handItem)
    {
        var room = new WiredRoom(6, 6);
        var avatar = room.Enter(1, 2, 2);
        await room.Harness.Module<RoomAvatarModule>().SetHandItemAsync(avatar, handItem, Ct);

        (await room.Harness.Room.UseHandItemAsync(room.ContextFor(avatar), Ct)).Should().BeFalse();

        Uses(room).Should().BeEmpty();
    }

    [Fact]
    public async Task An_item_put_down_mid_sip_ends_the_sip_with_it()
    {
        var room = new WiredRoom(6, 6);
        var avatar = room.Enter(1, 2, 2);
        var avatars = room.Harness.Module<RoomAvatarModule>();
        await avatars.SetHandItemAsync(avatar, 5, Ct);
        await avatars.UseHandItemAsync(avatar, Ct);

        await avatars.SetHandItemAsync(avatar, 0, Ct);
        await TickAsync(room, 2_000);

        Uses(room).Should().Equal(5);
    }

    private static IEnumerable<int> Uses(WiredRoom room) =>
        room.Harness.Fakes.SentToRoom<UseObjectMessageComposer>().Select(x => x.ItemType);

    private static Task TickAsync(WiredRoom room, int ms)
    {
        room.Clock.AdvanceMs(ms);

        return room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(
            room.Harness.Room.NowMs(),
            Ct
        );
    }
}
