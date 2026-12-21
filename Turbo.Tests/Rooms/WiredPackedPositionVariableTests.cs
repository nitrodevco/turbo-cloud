using FluentAssertions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired.Variables;
using Turbo.Rooms.Wired.Variables.Furniture;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// <c>@position</c> and <c>@occupation</c> (official, October 2026), with the numbers of the Wired
/// Faculty tutorial "Info on @position and @occupation": x 13, y 16 is 3344; x 1, y 5, rotation 3
/// is 66819; writing 1285 moves a chair from 1,1 to 5,5 in one move. <c>@rotation</c>, which
/// <c>@occupation</c> carries, counts the furni's place among the directions it can face: a chair
/// (0, 2, 4 and 6) facing 2, 4 and 6 read 1, 2 and 3 (lab recording qlab-ctx21, 2026-12-20), and
/// a floor switch (2 and 6) facing 6 read 1 (official client capture 2026-12-21).
/// </summary>
public sealed class WiredPackedPositionVariableTests
{
    private const int CHAIR = 20;

    private readonly WiredRoom _room = new(20, 20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Position_packs_x_and_y_into_one_value()
    {
        _room.AddFloorItem(CHAIR, 13, 16);
        var variable = Register(new FurniturePositionVariable(_room.Harness.Room));

        Read(variable).Should().Be(3344);
    }

    [Fact]
    public void Occupation_packs_x_y_and_rotation_into_one_value()
    {
        var chair = _room.AddFloorItem(CHAIR, 1, 5);
        chair.SetRotation(Rotation.West);
        var variable = Register(new FurnitureOccupationVariable(_room.Harness.Room));

        Read(variable).Should().Be(66819);
    }

    [Theory]
    [InlineData(Rotation.North, 0)]
    [InlineData(Rotation.East, 1)]
    [InlineData(Rotation.South, 2)]
    [InlineData(Rotation.West, 3)]
    public void Rotation_counts_quarter_turns(Rotation facing, int read)
    {
        var chair = _room.AddFloorItem(CHAIR, 1, 1);
        chair.SetRotation(facing);
        var variable = Register(new FurnitureRotationVariable(_room.Harness.Room));

        Read(variable).Should().Be(read);
    }

    /// <summary>
    /// Habbo counted each furni's place among its own directions, and <c>@occupation</c>'s last
    /// byte the same (official client capture 2026-12-21, WIRED TEST): a floor switch, a
    /// greenhouse corner, a stage screen and a football.
    /// </summary>
    [Theory]
    [InlineData(new[] { 2, 6 }, 6, 1)]
    [InlineData(new[] { 1, 3, 5, 7 }, 5, 2)]
    [InlineData(new[] { 2, 4, 7 }, 7, 2)]
    [InlineData(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, 5, 5)]
    public void Rotation_counts_the_furnis_place_among_its_directions(
        int[] directions,
        int facing,
        int read
    )
    {
        var furni = _room.AddFloorItem(
            CHAIR,
            1,
            5,
            directions: [.. directions.Select(x => (Rotation)x)]
        );
        furni.SetRotation((Rotation)facing);
        var rotation = Register(new FurnitureRotationVariable(_room.Harness.Room));
        var occupation = Register(new FurnitureOccupationVariable(_room.Harness.Room));

        Read(rotation).Should().Be(read);
        Read(occupation).Should().Be((1 << 16) | (5 << 8) | read);
    }

    /// <summary>
    /// A number written to <c>@rotation</c> turns the furni to its direction at that place, and one
    /// past its last leaves it as it stands: a floor switch written 1 turned from 2 to 6 and
    /// written 2 stayed, a greenhouse corner written 2 turned from 1 to 5, a stage screen from 2 to
    /// 7, and a football written 5 from 0 to 5 (official client capture 2026-12-21).
    /// </summary>
    [Theory]
    [InlineData(new[] { 2, 6 }, 2, 1, 6)]
    [InlineData(new[] { 2, 6 }, 2, 2, 2)]
    [InlineData(new[] { 1, 3, 5, 7 }, 1, 2, 5)]
    [InlineData(new[] { 2, 4, 7 }, 2, 2, 7)]
    [InlineData(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, 0, 5, 5)]
    public async Task Writing_rotation_turns_the_furni_to_its_direction_at_that_place(
        int[] directions,
        int from,
        int written,
        int facing
    )
    {
        var furni = _room.AddFloorItem(
            CHAIR,
            1,
            1,
            directions: [.. directions.Select(x => (Rotation)x)]
        );
        furni.SetRotation((Rotation)from);
        var variable = Register(new FurnitureRotationVariable(_room.Harness.Room));

        await Write(variable, written);

        furni.Rotation.Should().Be((Rotation)facing);
    }

    [Theory]
    [InlineData(Rotation.South)]
    [InlineData(Rotation.West)]
    public void A_wall_item_reads_rotation_0_on_either_wall(Rotation wall)
    {
        // Posters on Habbo's left wall and on its right read 0 alike: the wall a wall item hangs on
        // is not its rotation (official client capture 2026-12-21).
        var poster = _room.AddWallItem(CHAIR);
        poster.SetRotation(wall);
        var variable = Register(new FurnitureRotationVariable(_room.Harness.Room));

        Read(variable).Should().Be(0);
    }

    [Fact]
    public async Task Writing_rotation_turns_the_furni_by_quarter_turns()
    {
        var chair = _room.AddFloorItem(CHAIR, 1, 1);
        var variable = Register(new FurnitureRotationVariable(_room.Harness.Room));

        (await Write(variable, 3)).Should().BeTrue();

        chair.Rotation.Should().Be(Rotation.West);
    }

    [Fact]
    public async Task A_turn_the_furni_cannot_make_moves_and_turns_nothing()
    {
        // A table that faces 0 and 2, quarter turns 0 and 1, as Habbo's 2x2 Lodge table took
        // only those and refused the others whole (QX notes of 2026-10-14).
        var table = _room.AddFloorItem(CHAIR, 1, 1, directions: [Rotation.North, Rotation.East]);
        var rotation = Register(new FurnitureRotationVariable(_room.Harness.Room));
        var occupation = Register(new FurnitureOccupationVariable(_room.Harness.Room));

        await Write(rotation, 2);
        await Write(occupation, (4 << 16) | (6 << 8) | 3);

        (table.X, table.Y, table.Rotation).Should().Be((1, 1, Rotation.North));

        (await Write(occupation, (4 << 16) | (6 << 8) | 1)).Should().BeTrue();

        (table.X, table.Y, table.Rotation).Should().Be((4, 6, Rotation.East));
    }

    [Fact]
    public async Task A_room_direction_written_to_rotation_leaves_the_furni_as_it_stands()
    {
        // Habbo ignored 4 written to @rotation (QX notes of 2026-10-15).
        var chair = _room.AddFloorItem(CHAIR, 1, 1);
        chair.SetRotation(Rotation.East);
        var variable = Register(new FurnitureRotationVariable(_room.Harness.Room));

        await Write(variable, 4);

        chair.Rotation.Should().Be(Rotation.East);
    }

    [Fact]
    public async Task Writing_position_moves_the_furni_to_both_coordinates_at_once()
    {
        var chair = _room.AddFloorItem(CHAIR, 1, 1);
        var variable = Register(new FurniturePositionVariable(_room.Harness.Room));

        (await Write(variable, 1285)).Should().BeTrue();

        (chair.X, chair.Y).Should().Be((5, 5));
    }

    [Fact]
    public async Task Writing_occupation_moves_and_turns_the_furni()
    {
        var chair = _room.AddFloorItem(CHAIR, 1, 1);
        var variable = Register(new FurnitureOccupationVariable(_room.Harness.Room));

        (await Write(variable, (4 << 16) | (6 << 8) | 2)).Should().BeTrue();

        (chair.X, chair.Y, chair.Rotation).Should().Be((4, 6, Rotation.South));
    }

    /// <summary>
    /// Habbo refused a negative value, one past 24 bits and a rotation the furni has no direction
    /// at, moving nothing (QX notes of 2026-10-14); none is masked into a tile.
    /// </summary>
    [Theory]
    [InlineData((4 << 16) | (6 << 8) | 4)]
    [InlineData((1 << 24) | (4 << 16) | (6 << 8))]
    [InlineData(int.MinValue | (4 << 16) | (6 << 8))]
    public async Task An_occupation_Habbo_refuses_leaves_the_furni_where_and_as_it_stands(int value)
    {
        var chair = _room.AddFloorItem(CHAIR, 1, 1);
        var variable = Register(new FurnitureOccupationVariable(_room.Harness.Room));

        await Write(variable, value);

        (chair.X, chair.Y, chair.Rotation).Should().Be((1, 1, Rotation.North));
    }

    [Fact]
    public void Both_say_they_have_a_text_connector_so_the_client_shows_the_parts()
    {
        // Util.getPackedVariableText returns null for a variable without hasTextConnector; the
        // official inspection shows @position as "x: 14, y: 22" (Discord 07/10/2026).
        new FurniturePositionVariable(_room.Harness.Room)
            .GetVarSnapshot()
            .Flags.Should()
            .HaveFlag(WiredVariableFlags.HasTextConnector);
        new FurnitureOccupationVariable(_room.Harness.Room)
            .GetVarSnapshot()
            .Flags.Should()
            .HaveFlag(WiredVariableFlags.HasTextConnector);
    }

    private WiredInternalVariable Register(WiredInternalVariable variable)
    {
        _room.Harness.Room.WiredSystem.VariablesById()[variable.GetVarSnapshot().VariableId] =
            variable;

        return variable;
    }

    private static WiredVariableKey Key(WiredInternalVariable variable) =>
        new(variable.GetVarSnapshot().VariableId, WiredVariableTargetType.Furni, CHAIR);

    private static long Read(WiredInternalVariable variable)
    {
        variable.TryGetValue(Key(variable), out var value).Should().BeTrue();

        return value.Value;
    }

    private Task<bool> Write(WiredInternalVariable variable, int value) =>
        _room.Harness.Room.WiredSystem.ApplyVariableMenuOperationAsync(
            new WiredVariableBinding(WiredVariableTargetType.Furni, CHAIR),
            variable.GetVarSnapshot().VariableId,
            WiredVariableMenuOperationType.SetValue,
            value,
            Ct
        );
}
