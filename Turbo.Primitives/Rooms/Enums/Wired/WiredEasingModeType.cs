namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>
/// How the client eases a wired fade or highlight in (Flash <c>FurniTransparencyEasingMode</c>;
/// the Set Visibility and Set Highlight editors both offer these five).
/// </summary>
public enum WiredEasingModeType
{
    Instant = 0,
    Linear = 1,
    EaseIn = 2,
    EaseOut = 3,
    EaseInOut = 4,
}
