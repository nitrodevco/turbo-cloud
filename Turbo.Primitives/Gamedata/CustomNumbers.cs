namespace Turbo.Primitives.Gamedata;

/// <summary>
/// Where the hotel's own numbers start, for everything the client knows by a number: what staff
/// make and what packs bring. What comes from Habbo keeps Habbo's number, which is far below, so
/// a later release finds its own free; the few of Habbo's that lie in a range are skipped. A
/// number once given stays. A range with an end is full past it, and says so
/// (<see cref="NumberRange.Full"/>).
/// </summary>
public static class CustomNumbers
{
    /// <summary>Floor and wall furni, each counted by itself.</summary>
    public const int FURNI_START = 50_000;

    public const int ACHIEVEMENT_START = 50_000;

    /// <summary>The pieces a figure names. The client's own figure data has a piece 99999.</summary>
    public static readonly NumberRange CLOTHING = new("clothing pieces", 20_000, 99_998);

    /// <summary>The parts a piece is drawn from, which a clothing library's pictures are named by.</summary>
    public static readonly NumberRange CLOTHING_PARTS = new("clothing parts", 20_000, 99_998);

    /// <summary>One of a kind across every palette. The client has its own from 10001 up, for swimwear.</summary>
    public static readonly NumberRange CLOTHING_COLORS = new("clothing colours", 5_000, 9_999);

    /// <summary>The client's wired box that gives an effect takes none above 10000.</summary>
    public static readonly NumberRange EFFECTS = new("effects", 500, 9_999);

    /// <summary>Kept low: a pet type's number is its place in a list every client loads.</summary>
    public static readonly NumberRange PETS = new("pets", 100, 999);

    /// <summary>The client reads a bubble from 1000 up as an NFT one.</summary>
    public static readonly NumberRange CHAT_STYLES = new("chat bubbles", 500, 999);
}
