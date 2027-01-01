namespace Turbo.Primitives.Gamedata;

/// <summary>The numbers the hotel gives to one kind of thing of its own (<see cref="CustomNumbers"/>).</summary>
/// <param name="What">What is numbered, as a sentence names several of them.</param>
/// <param name="First">The lowest one.</param>
/// <param name="Last">The highest one: the numbers above mean something else to the client.</param>
public sealed record NumberRange(string What, int First, int Last)
{
    public bool Contains(int number) => number >= First && number <= Last;

    /// <summary>Why the hotel has no number for another.</summary>
    public string Full =>
        $"The hotel's own {What} are numbered {First} to {Last}, and every one of those is taken.";
}
