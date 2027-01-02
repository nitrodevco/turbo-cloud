using System;
using Turbo.Primitives.Furniture.Enums;

namespace Turbo.Primitives.Packs;

/// <summary>
/// How a pack names its furniture (<c>content/furniture.json</c>): by its kind and classname
/// (<c>floor:throne</c>), since a floor and a wall item may share a classname.
/// </summary>
public static class PackFurniture
{
    /// <summary>The section that brings it.</summary>
    public const string SECTION = "furniture";

    public const string FLOOR = "floor";
    public const string WALL = "wall";

    /// <summary>What separates the kind from the classname.</summary>
    private const char MARK = ':';

    public static string KeyOf(ProductType type, string className) =>
        $"{NameOf(type)}{MARK}{className}";

    /// <summary>The kind and classname a key names; null for a key of no furni.</summary>
    public static (ProductType Type, string ClassName)? Named(string key)
    {
        var mark = key.IndexOf(MARK, StringComparison.Ordinal);

        return mark > 0 && TypeOf(key[..mark]) is { } type && mark < key.Length - 1
            ? (type, key[(mark + 1)..])
            : null;
    }

    public static string NameOf(ProductType type) => type == ProductType.Wall ? WALL : FLOOR;

    public static ProductType? TypeOf(string? name) =>
        name switch
        {
            FLOOR => ProductType.Floor,
            WALL => ProductType.Wall,
            _ => null,
        };
}
