using System.Collections.Generic;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// A room's settings, all of them, as the owner's settings dialog saves them. Enums by name. A
/// password door keeps its password when <c>Password</c> is left empty. Two more are staff's:
/// <c>PublicCategoryId</c> is the Public tab category the room is listed in (where it is in
/// several, it stands for the first): another moves it there, 0 takes it out, null leaves it as it
/// is. <c>StaffPick</c> null leaves the staff pick as it is.
/// </summary>
public sealed record RoomSettingsRequest(
    string? Name,
    string? Description,
    string? DoorMode,
    string? Password,
    int MaxPlayers,
    int? CategoryId,
    IReadOnlyList<string>? Tags,
    string? TradeMode,
    bool AllowPets,
    bool AllowPetsEat,
    bool AllowWalkThrough,
    bool HideWalls,
    string? WallThickness,
    string? FloorThickness,
    string? WhoCanMute,
    string? WhoCanKick,
    string? WhoCanBan,
    string? ChatFloodProtection,
    bool LeaveOnDoorTile,
    bool IdleSleepEnabled,
    int IdleSleepTimeoutSeconds,
    bool IdleAutokickEnabled,
    int IdleAutokickTimeoutSeconds,
    bool MuteAllPets,
    int? PublicCategoryId = null,
    bool? StaffPick = null
);
