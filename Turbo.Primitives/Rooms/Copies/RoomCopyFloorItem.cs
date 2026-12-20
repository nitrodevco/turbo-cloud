namespace Turbo.Primitives.Rooms.Copies;

/// <summary>A floor furni where it stood.</summary>
public sealed record RoomCopyFloorItem
{
    public long Id { get; init; }

    /// <summary>
    /// Its furnidata class name, which is all a copy knows a furni by: a number means one furni on
    /// the hotel it was read from and another here. One without a name is left out.
    /// </summary>
    public string? Name { get; init; }

    public int X { get; init; }
    public int Y { get; init; }
    public double Z { get; init; }
    public int Rotation { get; init; }

    /// <summary>For half of a linked pair (a teleporter, a room linker): the item id of its other half.</summary>
    public long Extra { get; init; }

    /// <summary>Wired's copy of a furni, or a rented one: gone before long on the other hotel.</summary>
    public bool Temporary { get; init; }

    public RoomCopyStuffData? Data { get; init; }

    /// <summary>What its wired editor was sent; null for any other furni, and for a box the script could not read.</summary>
    public RoomCopyWired? Wired { get; init; }

    public RoomCopyContract? Contract { get; init; }
    public RoomCopyLabel? Label { get; init; }
}
