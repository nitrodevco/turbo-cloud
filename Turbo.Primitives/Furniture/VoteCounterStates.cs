namespace Turbo.Primitives.Furniture;

/// <summary>A vote counter's states as the client draws them: its lamp red, then green.</summary>
public static class VoteCounterStates
{
    /// <summary>The count is over, and its total stays on show.</summary>
    public const int CLOSED = 0;

    /// <summary>It adds up the number signs held up in the room.</summary>
    public const int COUNTING = 1;

    /// <summary>The highest sign with a number on it; the ones past it are pictures (a heart, a skull).</summary>
    public const int HIGHEST_NUMBER_SIGN = 10;
}
