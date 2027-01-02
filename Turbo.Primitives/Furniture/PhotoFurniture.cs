using System;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Primitives.Furniture;

/// <summary>
/// A photo on the wall: the client opens its photo viewer on a wall item whose class starts with
/// <see cref="CLASS_PREFIX"/>, whichever of its sizes and frames it is
/// (<c>external_image_wallitem_poster_small</c> is the camera's own).
/// </summary>
public static class PhotoFurniture
{
    public const string CLASS_PREFIX = "external_image_wallitem";

    public static bool IsPhoto(FurnitureDefinitionSnapshot definition) =>
        definition.ProductType == ProductType.Wall
        && definition.Name.StartsWith(CLASS_PREFIX, StringComparison.OrdinalIgnoreCase);
}
