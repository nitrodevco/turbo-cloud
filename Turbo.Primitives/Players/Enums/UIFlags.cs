using System;

namespace Turbo.Primitives.Players.Enums;

[Flags]
public enum UIFlags
{
    None = 0,
    FriendBarExpanded = 1 << 0,
    RoomToolsExpanded = 1 << 1,

    /// <summary>
    /// Client build 147: the player skips the warning before a room's custom (wired UI) windows.
    /// </summary>
    WiredUIWarningIgnored = 1 << 2,
}
