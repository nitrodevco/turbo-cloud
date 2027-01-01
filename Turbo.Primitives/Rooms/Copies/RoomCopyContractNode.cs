namespace Turbo.Primitives.Rooms.Copies;

/// <summary>One line of a contract's side: coins, or so many of a furni.</summary>
public sealed record RoomCopyContractNode
{
    public int Amount { get; init; }
    public bool Coins { get; init; }

    /// <summary>The furni's class name; null for coins, or when the client's furnidata had not loaded.</summary>
    public string? Name { get; init; }

    public bool? Wall { get; init; }
    public int? Sprite { get; init; }
    public string? Poster { get; init; }
}
