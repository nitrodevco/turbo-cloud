namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>Why a client took a cinematic speech card down by itself (<c>WiredCinematicSpeechDone</c>).</summary>
public enum WiredSpeechDoneReasonType
{
    /// <summary>The viewer clicked "Next".</summary>
    Next = 0,

    /// <summary>The card's time was over.</summary>
    Timeout = 1,

    /// <summary>The speaker left the viewer's room.</summary>
    Cancelled = 2,
}
