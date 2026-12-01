using FluentAssertions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Rooms.Wired;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// What a run of a stack's effects tells the room of its moves: one move per furni, in the order
/// the furni first moved, carried from where the furni stood to where the effects leave it; with
/// "Execute In Order" a turn ends what was held of its furni, which then goes last. The held moves
/// are found by furni id, and a furni that goes last leaves a gap where it was: the gap is never
/// told and the order stays the one the list kept before.
/// </summary>
public sealed class WiredHeldMovesOrderTests
{
    private const int A = 1;
    private const int B = 2;
    private const int C = 3;

    [Fact]
    public void Without_execute_in_order_a_furni_moved_twice_keeps_its_place_and_first_source()
    {
        var held = new WiredHeldMoves(inOrder: false);

        Hold(held, Move(A, (1, 1), (2, 1)), Move(B, (5, 5), (6, 5)));
        Hold(held, Move(A, (2, 1), (3, 1)));

        Told(held).Should().Equal("1:1,1>3,1", "2:5,5>6,5");
        held.PlainUpdates.Should().BeEmpty();
    }

    [Fact]
    public void In_order_a_turn_sends_its_furni_last_and_a_move_after_it_stays_there()
    {
        var held = new WiredHeldMoves(inOrder: true);

        Hold(held, Move(A, (1, 1), (2, 1)), Move(B, (5, 5), (6, 5)));
        // A only turns: what was held of it ends, and it goes after B.
        Hold(held, Move(A, (2, 1), (2, 1)));
        held.PlainUpdates.Should().Equal((RoomObjectId)A);

        // A moves on from the turn: in A's new place, from where the turn left it.
        Hold(held, Move(A, (2, 1), (3, 1)));
        Hold(held, Move(C, (7, 7), (7, 8)));

        Told(held).Should().Equal("2:5,5>6,5", "1:2,1>3,1", "3:7,7>7,8");
        held.PlainUpdates.Should().BeEmpty();

        held.Clear();
        held.IsEmpty.Should().BeTrue();
        Told(held).Should().BeEmpty();
    }

    [Fact]
    public void A_users_last_direction_is_kept_in_the_place_of_its_first()
    {
        var held = new WiredHeldMoves(inOrder: false);

        Hold(held, directions: [Direction(A, Rotation.North), Direction(B, Rotation.East)]);
        Hold(held, directions: [Direction(A, Rotation.South)]);

        held.UserDirections.Select(x => (x.ObjectId.Value, x.BodyRotation))
            .Should()
            .Equal((A, Rotation.South), (B, Rotation.East));
    }

    private static void Hold(WiredHeldMoves held, params WiredFloorItemMovementSnapshot[] moves) =>
        held.Hold([.. moves], [], [], []);

    private static void Hold(WiredHeldMoves held, List<WiredUserDirectionSnapshot> directions) =>
        held.Hold([], [], [], directions);

    private static IEnumerable<string> Told(WiredHeldMoves held) =>
        held.FloorMoves.Select(x =>
            $"{x.ObjectId.Value}:{x.SourceX},{x.SourceY}>{x.TargetX},{x.TargetY}"
        );

    private static WiredFloorItemMovementSnapshot Move(
        int objectId,
        (int X, int Y) from,
        (int X, int Y) to
    ) =>
        new()
        {
            ObjectId = objectId,
            SourceX = from.X,
            SourceY = from.Y,
            SourceZ = Altitude.Zero,
            TargetX = to.X,
            TargetY = to.Y,
            TargetZ = Altitude.Zero,
            Rotation = Rotation.North,
            AnimationTime = 500,
            CurveStrength = null,
            OvershootDistance = null,
        };

    private static WiredUserDirectionSnapshot Direction(int objectId, Rotation rotation) =>
        new()
        {
            ObjectId = objectId,
            BodyRotation = rotation,
            HeadRotation = rotation,
        };
}
