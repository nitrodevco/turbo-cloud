using System.Collections.Generic;

namespace Turbo.Assets.Conversion;

/// <summary>A layer of a furniture's icon, as <see cref="FurnitureIcon"/> draws it.</summary>
/// <param name="Id">Its number.</param>
/// <param name="Letter">The letter its asset is named with.</param>
/// <param name="Frame">The sheet frame it draws; null when the bundle has none for it.</param>
/// <param name="Ink">How it is blended, in lower case: <c>normal</c>, <c>add</c>, <c>subtract</c>.</param>
/// <param name="Alpha">How opaque it is, of 255.</param>
/// <param name="Z">What it is drawn over: layers are drawn by <c>z + id</c>.</param>
/// <param name="Tag">What it is of a group's: <c>COLOR1</c>, <c>COLOR2</c>, <c>BADGE</c>.</param>
/// <param name="Tints">Its tint for each colour that has one, by the colour's id.</param>
public sealed record FurnitureIconLayer(
    int Id,
    char Letter,
    string? Frame,
    string Ink,
    double Alpha,
    int Z,
    string Tag,
    IReadOnlyDictionary<int, int> Tints
);
