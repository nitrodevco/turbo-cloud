namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>
/// The answer to a press in a wired window (habbo-js 140 <c>UnknownClass_ca8229</c>). The client
/// only tells the first from the others: a cutscene closes on it, the rest unlock on any. What
/// sets 1 and 2 apart on Habbo is not known; the split here is this server's.
/// </summary>
public enum WiredUiInputResultType
{
    Accepted = 0,

    /// <summary>The window is not open for this user, or has no such input.</summary>
    Refused = 1,

    /// <summary>Too many inputs in a short time.</summary>
    Ignored = 2,
}
