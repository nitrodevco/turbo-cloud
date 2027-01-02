using System.Collections.Generic;

namespace Turbo.Primitives.Rooms.Copies;

/// <summary>
/// The room's card and settings. The numbers are the client's own (door mode, trade mode, who may
/// moderate), which Turbo's enums share.
/// </summary>
public sealed record RoomCopyRoom
{
    public string? Name { get; init; }
    public string? Description { get; init; }
    public string? OwnerName { get; init; }
    public string? GroupName { get; init; }

    /// <summary>
    /// The navigator category the room is in, by name. A room built from the copy goes into this
    /// hotel's category of that name, when it has one its owner may use. The number a file from
    /// Habbo has as <c>category</c> is Habbo's, and is not read.
    /// </summary>
    public string? CategoryName { get; init; }

    public int DoorMode { get; init; }
    public int MaxUsers { get; init; }
    public int TradeMode { get; init; }
    public IReadOnlyList<string?> Tags { get; init; } = [];
    public bool AllowPets { get; init; }
    public int? WhoCanMute { get; init; }
    public int? WhoCanKick { get; init; }
    public int? WhoCanBan { get; init; }
    public int? ChatFlood { get; init; }

    /// <summary>The settings page, which only the room's owner is sent.</summary>
    public RoomCopySettings? Settings { get; init; }

    /// <summary>The room's wired settings, which only its owner is sent.</summary>
    public RoomCopyWiredSettings? Wired { get; init; }
}
