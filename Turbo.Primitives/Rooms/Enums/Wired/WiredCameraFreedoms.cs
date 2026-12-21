using System;

namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>What a user whose camera wired controls may still do; the room refuses the rest.</summary>
[Flags]
public enum WiredCameraFreedoms
{
    None = 0,
    Walk = 1,

    /// <summary>Use furni: "Allow interacting with furniture".</summary>
    UseFurni = 2,
    ClickUsers = 4,
    ClickFurni = 8,

    /// <summary>Give the camera back with "Skip".</summary>
    Skip = 16,

    /// <summary>
    /// Talk: the chat bar, which shows only while room speech stays visible. Without it Habbo
    /// drops what the user says, and wired does not hear it either (official client capture
    /// 2026-12-21).
    /// </summary>
    Chat = 32,
}
