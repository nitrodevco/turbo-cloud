using Turbo.Primitives.Players;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>What a copied room is made as here.</summary>
public sealed record RoomCopyTarget
{
    public required PlayerId OwnerId { get; init; }

    /// <summary>The room's name; empty for the copy's own.</summary>
    public required string Name { get; init; }

    /// <summary>The navigator category; 0 for none.</summary>
    public int CategoryId { get; init; }

    /// <summary>Who is building it, which the movement record names.</summary>
    public required PlayerId BuilderId { get; init; }
}
