using System;

namespace Turbo.Primitives.Furniture;

/// <summary>
/// Gate state values as the client renders them: 0 is shut and blocks the tile, 1 is open and
/// lets an avatar through. The plain gate, the one-way gate and the HC gate (its bars across,
/// then drawn back) are drawn from this table.
/// </summary>
public static class GateStates
{
    public const int CLOSED = 0;
    public const int OPEN = 1;

    /// <summary>
    /// How long a one-way gate or an HC gate stays open behind the avatar that went through,
    /// and how long it waits again while someone still stands in it. Habbo's value, not a
    /// hotel's to choose.
    /// </summary>
    public static readonly TimeSpan CLOSE_DELAY = TimeSpan.FromSeconds(2);
}
