using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Players;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// The Show Message bubbles each player in the room was given lately, for the limits of
/// <c>WiredConfig</c> (<c>MessagesPerBurst</c>, <c>MessagesPerWindow</c>).
/// </summary>
public sealed partial class RoomWiredSystem
{
    private readonly Dictionary<PlayerId, Queue<long>> _messagesAtByPlayerId = [];

    /// <summary>
    /// Whether one more bubble may be shown over a player now, and counts it when it may. One that
    /// may not is not counted: the next gets through as soon as the oldest is out of the window.
    /// </summary>
    public bool TakeMessage(PlayerId playerId)
    {
        if (!_messagesAtByPlayerId.TryGetValue(playerId, out var shownAt))
            _messagesAtByPlayerId[playerId] = shownAt = new Queue<long>();

        var now = NowMs();
        var longest = long.Max(WiredConfig.MessageBurstWindowMs, WiredConfig.MessageWindowMs);

        while (shownAt.TryPeek(out var oldest) && oldest <= now - longest)
            shownAt.Dequeue();

        if (
            IsFull(WiredConfig.MessagesPerBurst, WiredConfig.MessageBurstWindowMs)
            || IsFull(WiredConfig.MessagesPerWindow, WiredConfig.MessageWindowMs)
        )
            return false;

        shownAt.Enqueue(now);

        return true;

        bool IsFull(int most, int windowMs) =>
            most > 0 && shownAt.Count(at => at > now - windowMs) >= most;
    }
}
