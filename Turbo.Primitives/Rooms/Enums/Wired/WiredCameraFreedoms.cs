using System;

namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>
/// What a user whose camera wired controls may still do; the room refuses the rest. The box's
/// other switches (zooming, clicking users, clicking furni) are the client's alone: Habbo's room
/// answered such clicks under a box that left neither (official client capture 2026-12-27).
/// </summary>
[Flags]
public enum WiredCameraFreedoms
{
    None = 0,
    Walk = 1,

    /// <summary>Use furni: "Allow interacting with furniture".</summary>
    UseFurni = 2,

    /// <summary>Give the camera back with "Skip".</summary>
    Skip = 4,

    /// <summary>
    /// Talk: the chat bar, which shows only while room speech stays visible. Without it Habbo
    /// drops what the user says, and wired does not hear it either (official client capture
    /// 2026-12-21).
    /// </summary>
    Chat = 8,
}
