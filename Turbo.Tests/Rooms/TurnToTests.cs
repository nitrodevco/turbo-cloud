using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Room.Avatar;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Client build 116's drag to turn: the player presses on their own avatar, drags it round and
/// lets go, and the client sends the tile next to the avatar in the direction it shows (7750,
/// the port's own header). The avatar turns whole, unlike a look (LookTo), which turns the head
/// only for a target ahead or one octant off. The client draws the turn before it sends it, so
/// the room always sends the avatar's update back, which turns the drawing back where the room
/// did not turn it.
/// </summary>
public sealed class TurnToTests
{
    private const int ME = 1;

    private static readonly (int X, int Y)[] TargetOffsets =
    [
        (0, -1),
        (1, -1),
        (1, 0),
        (1, 1),
        (0, 1),
        (-1, 1),
        (-1, 0),
        (-1, -1),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static IEnumerable<object[]> Postures()
    {
        foreach (var posture in new[] { "stand", "floor-sit", "chair", "bed", "floor-lay" })
            for (var target = 0; target < TargetOffsets.Length; target++)
                yield return [posture, (Rotation)target];
    }

    [Theory]
    [MemberData(nameof(Postures))]
    public async Task A_turn_turns_the_whole_avatar_and_its_update_always_goes(
        string posture,
        Rotation target
    )
    {
        var room = new WiredRoom(16, 16);
        if (posture == "chair")
            room.AddFloorItem(10, 4, 4, canSit: true);
        if (posture == "bed")
            room.AddFloorItem(10, 4, 4, canLay: true);
        var avatar = room.Enter(ME, 4, 4, rotation: Rotation.East);
        if (posture is "floor-sit" or "chair")
            avatar.Sit(true, rot: Rotation.East);
        if (posture is "bed" or "floor-lay")
            avatar.Lay(true, rot: Rotation.East);
        avatar.HeadRevertAtMs = 1;
        avatar.GetSnapshot();

        var turned = await TurnAsync(
            room,
            avatar,
            4 + TargetOffsets[(int)target].X,
            4 + TargetOffsets[(int)target].Y
        );

        var held = posture is "chair" or "bed" or "floor-lay";
        // A floor sitter's body faces a straight direction, as for a look: the head takes the
        // diagonal and the body the straight one clockwise of it.
        var body = posture == "floor-sit" && (int)target % 2 == 1 ? target.Rotate(1) : target;

        turned.Should().Be(!held);
        avatar.Rotation.Should().Be(held ? Rotation.East : body);
        avatar.HeadRotation.Should().Be(held ? Rotation.East : target);
        avatar.IsDirty.Should().BeTrue("the client drew the turn already");
        avatar.HasStatus(AvatarStatusType.Sit).Should().Be(posture is "floor-sit" or "chair");
        avatar.HasStatus(AvatarStatusType.Lay).Should().Be(posture is "bed" or "floor-lay");
        if (!held)
            (avatar.HeadRevertAtMs != 0)
                .Should()
                .Be(body != target, "only a head left off the body looks back to it");
    }

    [Fact]
    public async Task A_target_in_the_heads_reach_turns_the_body_too_where_a_look_turns_the_head()
    {
        var room = new WiredRoom(16, 16);
        var avatar = room.Enter(ME, 4, 4, rotation: Rotation.East);

        await room.Harness.Room.LookToAsync(room.ContextFor(avatar), 5, 3, Ct);

        (avatar.Rotation, avatar.HeadRotation).Should().Be((Rotation.East, Rotation.NorthEast));

        await TurnAsync(room, avatar, 5, 3);

        (avatar.Rotation, avatar.HeadRotation)
            .Should()
            .Be((Rotation.NorthEast, Rotation.NorthEast));
    }

    [Fact]
    public async Task An_avatar_at_the_edge_turns_to_face_off_the_map()
    {
        var room = new WiredRoom(8, 8);
        var avatar = room.Enter(ME, 0, 3, rotation: Rotation.East);

        (await TurnAsync(room, avatar, -1, 3)).Should().BeTrue();

        (avatar.Rotation, avatar.HeadRotation).Should().Be((Rotation.West, Rotation.West));
    }

    [Fact]
    public async Task A_walking_avatar_and_its_own_tile_are_not_turned()
    {
        var room = new WiredRoom(8, 8);
        var avatar = room.Enter(ME, 3, 3, rotation: Rotation.East);

        (await TurnAsync(room, avatar, 3, 3)).Should().BeFalse();

        avatar.IsWalking = true;

        (await TurnAsync(room, avatar, 2, 3)).Should().BeFalse();
        avatar.Rotation.Should().Be(Rotation.East);
    }

    [Fact]
    public void The_packet_has_the_header_and_layout_the_client_writes()
    {
        PacketHarness.Incoming("TurnToMessageEvent").Should().Be(7750);
        PacketHarness
            .Parse(7750, PacketHarness.Payload(w => w.Int(5).Int(-1)))
            .Should()
            .Be(new TurnToMessage { X = 5, Y = -1 });
    }

    [Theory]
    [InlineData(9, true)]
    [InlineData(-1, false)]
    public async Task The_packet_turns_the_avatar_in_the_players_room(int roomId, bool asked)
    {
        var harness = new PacketHarness();

        harness.Fakes.Handlers[nameof(IRoomGrain.TurnToAsync)] = _ => Task.FromResult(true);

        await harness.SendAsync(
            7750,
            PacketHarness.Payload(w => w.Int(5).Int(4)),
            playerId: 7,
            roomId: roomId
        );

        var calls = harness.Fakes.Log.Of(nameof(IRoomGrain.TurnToAsync));

        if (!asked)
        {
            calls.Should().BeEmpty("a player in no room has no avatar to turn");

            return;
        }

        var call = calls.Should().ContainSingle().Subject;

        call.Key.Should().Be((long)roomId);
        call.Args[1].Should().Be(5);
        call.Args[2].Should().Be(4);
    }

    private static Task<bool> TurnAsync(WiredRoom room, RoomPlayerAvatar avatar, int x, int y) =>
        room.Harness.Room.TurnToAsync(room.ContextFor(avatar), x, y, Ct);
}
