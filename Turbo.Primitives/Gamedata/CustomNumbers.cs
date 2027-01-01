namespace Turbo.Primitives.Gamedata;

/// <summary>
/// Where the hotel's own numbers start, for everything the client knows by a number: what staff
/// make and what packs bring. What comes from Habbo keeps Habbo's number, which is far below, so
/// a later release finds its own free. The hotel gives a number when it makes the thing; no pack
/// names one, and a number once given stays. A range with an end is full past it, and says so:
/// the numbers above mean something else to the client.
/// </summary>
public static class CustomNumbers
{
    /// <summary>Floor and wall furni, each counted by itself.</summary>
    public const int FURNI_START = 50_000;
}
