using System;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Rooms.Copies;

/// <summary>
/// A copy's wall places recounted in the scale this hotel sends its rooms at. The client reads a
/// place's <c>l=</c> offsets in the scale of the room's floor plan (<c>LegacyWallGeometry.scale</c>):
/// one counted at 32 hangs where twice the offset does at 64, so doubling keeps it where it hung.
/// Going down a scale drops what does not divide, as the client does when it writes a place
/// (<c>getOldLocationString</c> truncates).
/// </summary>
internal readonly record struct RoomCopyWallScale(RoomScaleType From, RoomScaleType To)
{
    public static RoomCopyWallScale Of(RoomCopyModel model, RoomScaleType hotel) =>
        new(model.WallScale ?? RoomScaleType.Normal, hotel);

    /// <summary>Whether the copy says a scale the client does not have.</summary>
    public bool IsKnown => From is RoomScaleType.Small or RoomScaleType.Normal;

    public bool Changes => From != To;

    public int Offset(int offset) => Changes ? (int)((long)offset * (int)To / (int)From) : offset;

    public double Height(double height) =>
        Changes ? Math.Truncate(height * (int)To / (int)From) : height;
}
