using Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Primitives.Rooms.Snapshots.Wired;

/// <summary>
/// A WIRED Set Highlight as the client draws it (Flash <c>WiredFurnitureHighlightData</c>):
/// what it draws, its strength 0 (off) to 100, a 0xRRGGBB colour, whether it pulses and how it
/// eases in (<c>wiredfurni.params.set_furni_highlight.*</c>).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredHighlightSnapshot
{
    [Id(0)]
    public WiredHighlightType Type { get; init; }

    [Id(1)]
    public int Strength { get; init; }

    [Id(2)]
    public int Color { get; init; }

    [Id(3)]
    public WiredHighlightAnimationType AnimationMode { get; init; }

    [Id(4)]
    public WiredEasingModeType EasingMode { get; init; }
}

/// <summary>
/// A WIRED Set Visibility as the client draws it (Flash <c>WiredFurnitureTransparencyData</c>):
/// transparency 0 (opaque) to 100, whether clicks go through, and the easing.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredTransparencySnapshot
{
    [Id(0)]
    public int Transparency { get; init; }

    [Id(1)]
    public bool AllowClickThrough { get; init; }

    [Id(2)]
    public WiredEasingModeType EasingMode { get; init; }
}

/// <summary>
/// One highlight of <c>WiredFurniVisualizationState</c> / <c>WiredUserVisualizationState</c>:
/// <see cref="Id"/> is the furni id as wired names it to the client (negative for a wall item)
/// or the avatar's room index.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredHighlightStateEntry
{
    [Id(0)]
    public required int Id { get; init; }

    [Id(1)]
    public required WiredHighlightSnapshot Highlight { get; init; }
}

/// <summary>One transparency of <c>WiredFurniVisualizationState</c> / <c>WiredUserVisualizationState</c>.</summary>
[GenerateSerializer, Immutable]
public sealed record WiredTransparencyStateEntry
{
    [Id(0)]
    public required int Id { get; init; }

    [Id(1)]
    public required WiredTransparencySnapshot Transparency { get; init; }
}
