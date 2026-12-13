namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>
/// What a WIRED Set Highlight draws on its targets (Flash <c>WiredFurnitureHighlightData</c>,
/// <c>wiredfurni.params.set_furni_highlight.*</c>).
/// </summary>
public enum WiredHighlightType
{
    Outline = 0,
    SoftGlow = 1,
    Darken = 2,
    ColorTint = 3,
    Brighten = 4,
    NeonAura = 5,
}
