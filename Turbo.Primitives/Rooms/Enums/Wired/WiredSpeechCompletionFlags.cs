using System;

namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>
/// The ways a Cinematic Speech card can end that change the viewer's variable, as its editor
/// writes them ("Perform variable change when:").
/// </summary>
[Flags]
public enum WiredSpeechCompletionFlags
{
    None = 0,
    Next = 1,
    Timeout = 2,
    Replaced = 4,
    ClosedByWired = 8,
    SpeakerLeft = 16,
}
