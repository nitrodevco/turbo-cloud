namespace Turbo.Primitives.Furniture;

/// <summary>
/// Furni that show a picture of anyone's choosing in a room: the room background
/// (<c>ads_background</c>, Arcturus' <c>ads_bg</c>) and the billboards (<c>ads_mpu_*</c>).
/// </summary>
public static class RoomBrandingFurniture
{
    public const string LOGIC_NAME = "room_branding";

    /// <summary>
    /// The key of its map data the picture is under, as a full address: the client fills in no
    /// <c>${image.library.url}</c> there.
    /// </summary>
    public const string IMAGE_URL = "imageUrl";
}
