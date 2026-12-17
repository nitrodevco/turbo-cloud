using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Wired.Variables;

/// <summary>
/// Wired context section 12: whether "Set Speech Visibility" does anything where it stands, which
/// takes a "User Says Keyword" on its stack. Without one the editor shows a warning.
/// </summary>
[GenerateSerializer, Immutable]
public record WiredSpeechVisibilityContextSnapshot : WiredVariableContextSnapshot
{
    [Id(1)]
    public required bool IsInForce { get; init; }
}
