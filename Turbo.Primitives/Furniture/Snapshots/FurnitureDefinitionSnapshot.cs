using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Furniture.Snapshots;

[GenerateSerializer, Immutable]
public sealed record FurnitureDefinitionSnapshot
{
    /// <summary>
    /// The definition's id, which is also what the client knows the furni by: its furnidata
    /// <c>id</c> and the type every packet names it with.
    /// </summary>
    [Id(0)]
    public required int Id { get; init; }

    // 1 was the sprite id, which the definition's id replaced.

    [Id(2)]
    public required string Name { get; init; }

    [Id(3)]
    public required ProductType ProductType { get; init; }

    [Id(4)]
    public required FurnitureCategory FurniCategory { get; init; }

    [Id(5)]
    public required string LogicName { get; init; }

    [Id(6)]
    public required int TotalStates { get; init; }

    [Id(7)]
    public required int Width { get; init; }

    [Id(8)]
    public required int Length { get; init; }

    [Id(9)]
    public required Altitude StackHeight { get; init; }

    [Id(10)]
    public required bool CanStack { get; init; }

    [Id(11)]
    public required bool CanWalk { get; init; }

    [Id(12)]
    public required bool CanSit { get; init; }

    [Id(13)]
    public required bool CanLay { get; init; }

    [Id(14)]
    public required bool CanRecycle { get; init; }

    [Id(15)]
    public required bool CanTrade { get; init; }

    [Id(16)]
    public required bool CanGroup { get; init; }

    [Id(17)]
    public required bool CanSell { get; init; }

    /// <summary>
    /// The inventory's sellable flag (Flash <c>FurniView</c> shows "Sell in Marketplace" only
    /// for it) and what the marketplace takes: furni this hotel lets be sold
    /// (<see cref="CanSell"/>) that can be traded and is not credit furni. Every official
    /// inventory recorded (72 kinds) sends an untradeable item as unsellable (18 of 18) and of
    /// the tradeable ones only the credit furni (the bronze coin) as unsellable.
    /// </summary>
    public bool IsSellable => CanSell && CanTrade && !CreditFurniValue.TryParse(Name, out _);

    /// <summary>
    /// The inventory's recyclable flag (Flash <c>FurniData</c>): furni this hotel lets be
    /// recycled (<see cref="CanRecycle"/>) that can be traded. Every official inventory recorded
    /// (69 kinds) follows it; the recyclable but untradeable ones (bed_silo_two_notrd,
    /// usva_nt_shelf, guild_forum, ...) arrive as not recyclable.
    /// </summary>
    public bool IsRecyclable => CanRecycle && CanTrade;

    [Id(18)]
    public required FurnitureUsageType UsagePolicy { get; init; }

    [Id(19)]
    public required string? ExtraData { get; init; }

    /// <summary>
    /// The furnidata's <c>customparams</c>: what a type means by it is its own (a sound set's
    /// number, a roller's speed, a building block's height step).
    /// </summary>
    [Id(20)]
    public string? CustomParams { get; init; }

    /// <summary>The furnidata <c>name</c>: what players call the furni ("Small Block").</summary>
    [Id(21)]
    public string? PublicName { get; init; }

    /// <summary>
    /// The name to show players: <see cref="PublicName"/>, or the class name (<see cref="Name"/>)
    /// when the hotel's furnidata has none.
    /// </summary>
    public string DisplayName => string.IsNullOrWhiteSpace(PublicName) ? Name : PublicName;

    /// <summary>
    /// The directions it can face, in order, as its asset file gives them; empty when they are not
    /// known, and then it faces any (<see cref="CanFace"/>).
    /// </summary>
    [Id(22)]
    public ImmutableArray<Rotation> Directions { get; init; } = [];

    /// <summary>Whether it can face this way: any way when its directions are not known.</summary>
    public bool CanFace(Rotation rotation) =>
        Directions.IsDefaultOrEmpty || Directions.Contains(rotation);

    /// <summary>
    /// Where it faces among its <see cref="Directions"/>, counted from 0, as wired's
    /// <c>@rotation</c> reads it: a floor switch (2 and 6) facing 6 read 1, a greenhouse
    /// corner (1, 3, 5 and 7) facing 5 read 2 and a ball (all eight) facing 5 read 5 (official
    /// client capture 2026-12-21, WIRED TEST). Without known directions it counts quarter turns,
    /// as a chair (0, 2, 4 and 6) does; facing a way it does not have, as one turned before its
    /// directions were known may, it reads 0.
    /// </summary>
    public int DirectionIndex(Rotation facing)
    {
        if (Directions.IsDefaultOrEmpty)
            return (int)facing / 2;

        var index = Directions.IndexOf(facing);

        return index < 0 ? 0 : index;
    }

    /// <summary>
    /// The direction <see cref="DirectionIndex"/> counts as this number, or null for a number it
    /// has none at: <c>@rotation</c> set to 1 turned a floor switch from 2 to 6, and set to 2 left
    /// it as it stood (official client capture 2026-12-21).
    /// </summary>
    public Rotation? DirectionAt(int index)
    {
        if (Directions.IsDefaultOrEmpty)
            return index is >= 0 and <= 3 ? (Rotation)(index * 2) : null;

        return index >= 0 && index < Directions.Length ? Directions[index] : null;
    }

    /// <summary>The furnidata's <c>defaultdir</c>: the way it faces when nothing says otherwise.</summary>
    [Id(23)]
    public Rotation DefaultDirection { get; init; }

    /// <summary>
    /// The way a Habbo's move turns it: the way asked, or its default when it cannot face that
    /// one; the move is made either way. A floor switch (2 and 6, default 2) moved to 4 from 6,
    /// and a wired box (0 and 2, default 2) moved to 4 from 0, both faced 2 (official client
    /// capture 2026-12-21, WIRED TEST).
    /// </summary>
    public Rotation FacingAfterMove(Rotation asked) => CanFace(asked) ? asked : DefaultDirection;

    /// <summary>
    /// The way a Habbo's placement turns it, or null when it is refused: the way asked; 0 when it
    /// cannot face 0 is its default; any other way it cannot face is refused. A carpet (2 and 4,
    /// default 4) asked for 0 was placed at 4 and refused at 6; a lamp (0) was refused at 2, from
    /// the inventory and from Builders Club alike (official client capture 2026-12-21).
    /// </summary>
    public Rotation? FacingWhenPlaced(Rotation asked) =>
        CanFace(asked) ? asked
        : asked == Rotation.North ? DefaultDirection
        : null;

    /// <summary>
    /// The way one of wired's quarter turns leaves it: the next of its directions clockwise, or
    /// the one before, wrapping round, so a furni with two flips between them and one with one
    /// stays (Move And Rotate in place, official client capture 2026-12-21: a floor switch faced
    /// 2, 6, 2 clockwise and counter-clockwise alike). Facing a way it does not have, it steps
    /// from where that way sorts in, as the client's own turn does
    /// (<c>RoomObjectEventHandler</c>). Without known directions it turns a quarter.
    /// </summary>
    public Rotation Turned(Rotation from, bool clockwise)
    {
        if (Directions.IsDefaultOrEmpty)
            return from.Rotate(clockwise ? 2 : -2);

        var count = Directions.Length;
        var index = Directions.IndexOf(from);

        if (index < 0)
        {
            index = 0;

            while (index < count && Directions[index] < from)
                index++;

            index %= count;
        }

        return Directions[clockwise ? (index + 1) % count : (index - 1 + count) % count];
    }
}
