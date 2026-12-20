using Turbo.Primitives.Rooms.Copies;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// A room copy as its file has it and what to make of it here. Seeing what it would come to needs
/// the copy alone.
/// </summary>
public sealed record RoomCopyRequest
{
    public RoomCopy? Copy { get; init; }

    /// <summary>The player, by name, who gets the room and everything in it.</summary>
    public string? OwnerName { get; init; }

    public string? Name { get; init; }

    /// <summary>The room category; 0 for none, when the room goes in a Public tab category instead.</summary>
    public int CategoryId { get; init; }

    /// <summary>The Public tab category the room is put in, first; null or 0 for none.</summary>
    public int? PublicCategoryId { get; init; }
}
