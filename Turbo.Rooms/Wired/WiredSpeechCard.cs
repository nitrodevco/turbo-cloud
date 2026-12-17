using Turbo.Primitives.Rooms.Object;

namespace Turbo.Rooms.Wired;

/// <summary>A Cinematic Speech card as its box describes it.</summary>
internal sealed record WiredSpeechCard
{
    /// <summary>Who speaks: the furni or avatar the card points at.</summary>
    public required IRoomObject Speaker { get; init; }

    public required string Text { get; init; }

    /// <summary>How long the card stays once its text is out; 0 until something else ends it.</summary>
    public required int TimeoutMs { get; init; }

    /// <summary>How long after its text "Next" shows; -1 for no button.</summary>
    public required int NextAfterMs { get; init; }

    public required bool RevealsText { get; init; }

    public required bool SpeakerOnRight { get; init; }

    public WiredSpeechCompletion? Completion { get; init; }
}
