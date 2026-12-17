namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>
/// The answer to a press in a wired window (habbo-js 140 <c>UnknownClass_ca8229</c>). The client
/// only tells the first from the others: a cutscene closes on it, the rest unlock on any. The
/// hotel answered every press it did not take with 2 (official client capture 2026-12-17); what
/// its 1 says is not known, and it is not sent here.
/// </summary>
public enum WiredUiInputResultType
{
    Accepted = 0,

    /// <summary>
    /// The window is not open for this user (any more), has no such input, or the press came with
    /// a value.
    /// </summary>
    Refused = 2,
}
