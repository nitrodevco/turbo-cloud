using System;
using System.Globalization;

namespace Turbo.Primitives.Rooms;

/// <summary>
/// What the model row a room draws its own floor plan into is called: <c>room_&lt;room id&gt;</c>,
/// one per room. The floor plan save finds the row by this name, so nothing else may take one.
/// </summary>
public static class RoomModelNames
{
    private const string OWN_PREFIX = "room_";

    /// <summary>The name of the row holding the floor plan a room drew itself.</summary>
    public static string OwnedBy(int roomId) =>
        OWN_PREFIX + roomId.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether a name is one a room's own floor plan would be saved under.</summary>
    public static bool IsOwnedByARoom(string name) =>
        name.StartsWith(OWN_PREFIX, StringComparison.OrdinalIgnoreCase)
        && name.Length > OWN_PREFIX.Length
        && name.AsSpan(OWN_PREFIX.Length).IndexOfAnyExceptInRange('0', '9') < 0;
}
