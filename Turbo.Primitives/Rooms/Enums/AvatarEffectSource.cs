namespace Turbo.Primitives.Rooms.Enums;

/// <summary>
/// What put the effect on that an avatar wears. It decides whether the avatar keeps it, and
/// whether it is shown over a wired effect: that goes by what put it on, not by its id, since a
/// teleport's 4 covered a wired effect and a star shower's 4 did not (official client capture
/// 2026-12-23).
/// </summary>
public enum AvatarEffectSource
{
    /// <summary>
    /// Put on to stay until something takes it off: the player's own, an effect tile's, a game
    /// team's, a rider's. The only one the avatar goes back to after another.
    /// </summary>
    Kept,

    /// <summary>A furni the avatar stands on, for as long as it does (a trampoline).</summary>
    Area,

    /// <summary>An area that is swum in, which is shown over a wired effect.</summary>
    Water,

    /// <summary>A trap, for the time it holds.</summary>
    Trap,

    /// <summary>Wired's Freeze, or the game Freeze: a player a snowball froze, or a shield.</summary>
    Freeze,

    /// <summary>A wired teleport, or a wired kick on its way out.</summary>
    Teleport,
}
