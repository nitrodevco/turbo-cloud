using System;

namespace Turbo.Primitives.Rooms;

/// <summary>What the client takes a hand item's number to mean.</summary>
public static class HandItems
{
    /// <summary>
    /// The last one the client draws being used (<c>AvatarLogic</c>, and the avatar actions'
    /// <c>UseItem</c>): one above it is only held, and would be drawn as the first drink.
    /// </summary>
    public const int LAST_CONSUMABLE = 999;

    /// <summary>How long one sip lasts: as long as each the client plays by itself.</summary>
    public static readonly TimeSpan USE_DURATION = TimeSpan.FromSeconds(1);

    public static bool IsConsumable(int handItemId) => handItemId is > 0 and <= LAST_CONSUMABLE;
}
