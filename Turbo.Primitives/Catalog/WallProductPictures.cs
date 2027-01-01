using System;
using Turbo.Primitives.Furniture.Enums;

namespace Turbo.Primitives.Catalog;

/// <summary>
/// The pictures the client shows a catalog product of wallpaper, floor or landscape with, which has
/// no furniture icon: files of the image library's <c>catalogue/</c>, named by the product's
/// pattern (nitro-react <c>catalogProductIcons.ts</c>).
/// </summary>
public static class WallProductPictures
{
    /// <summary>
    /// The file for the pattern <paramref name="extraParam"/>: <c>th_wall_1001.png</c>,
    /// <c>th_floor_101.png</c>, <c>th_landscape_1_1_001.png</c> for <c>1.1</c>. Null for any other
    /// product, and for one without a pattern.
    /// </summary>
    public static string? FileOf(FurnitureCategory category, string? extraParam)
    {
        var pattern = extraParam?.Trim() ?? "";

        if (pattern.Length == 0)
            return null;

        return category switch
        {
            FurnitureCategory.WallPaper => $"th_wall_{pattern}.png",
            FurnitureCategory.Floor => $"th_floor_{pattern}.png",
            FurnitureCategory.Landscape => $"th_landscape_{FirstDotUnderscored(pattern)}_001.png",
            _ => null,
        };
    }

    // The client replaces the first dot alone.
    private static string FirstDotUnderscored(string pattern)
    {
        var dot = pattern.IndexOf('.', StringComparison.Ordinal);

        return dot < 0 ? pattern : $"{pattern[..dot]}_{pattern[(dot + 1)..]}";
    }
}
