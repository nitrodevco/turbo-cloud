namespace Turbo.Primitives.Furniture.ExtraData;

/// <summary>
/// How a pushable furni (the client's <c>furniture_pushable</c>: the footballs, the pucks, the
/// beach ball) is played where it is not played as a football, under <see cref="SECTION"/> in the
/// item's or the definition's extra data. Absent, it is a football whose kick goes the tiles its
/// definition's custom params start with.
/// </summary>
public sealed record PushableData
{
    public const string SECTION = "pushable";

    /// <summary>
    /// It is the Battle Banzai puck: every walk onto it kicks it, nobody uses or dribbles it, it
    /// rolls over the field's tiles and each one it lands on is a step of its kicker's team, and
    /// a wall or an avatar sends it straight back.
    /// </summary>
    public bool PlaysBanzai { get; init; }

    /// <summary>
    /// The time before each of its steps, the first too, in milliseconds. With one it shows no
    /// speed: its state stays 0 as it rolls. Without, it rolls at the football's two speeds.
    /// </summary>
    public int? StepMs { get; init; }
}
