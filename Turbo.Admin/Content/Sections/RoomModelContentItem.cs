using System.Collections.Generic;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A room model in a plugin's <c>content/room-models.json</c>: its name (its key), where its door
/// is and faces (0 to 7; north when left out), whether rooms can be made on it (yes when left
/// out), and its heightmap, one row a line.
/// </summary>
internal sealed record RoomModelContentItem(
    string? Name,
    int? DoorX,
    int? DoorY,
    int? DoorRotation,
    bool? Enabled,
    List<string>? Model
);
