using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Orleans.Streams;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Plugins.Messages;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Players.Grains;

internal sealed class PlayerPresenceLiveState
{
    public required PlayerId PlayerId { get; init; }
    public SessionKey SessionKey { get; set; } = SessionKey.Invalid;
    public long SessionGeneration { get; set; }
    public DateTime? AchievementOnlineSinceUtc { get; set; }

    /// <summary>When the session attached now began; null with none.</summary>
    public DateTime? SessionStartedUtc { get; set; }

    /// <summary>
    /// Protocol extensions the current session accepted, by name, at the agreed version. Cleared
    /// with every session change.
    /// </summary>
    public ImmutableDictionary<string, int> ClientCapabilities { get; set; } =
        ImmutableDictionary<string, int>.Empty;
    public RoomId ActiveRoomId { get; set; } = -1;
    public RoomId PendingRoomId { get; set; } = -1;
    public RoomEntryState PendingRoomState { get; set; } = RoomEntryState.None;

    /// <summary>How a furni said the player would arrive, and the room it said it for.</summary>
    public RoomId PendingEntryRoomId { get; set; } = -1;
    public RoomEntrySnapshot PendingEntry { get; set; } = RoomEntrySnapshot.Default;
    public DateTime PendingEntrySetAtUtc { get; set; }
    public DateTime ActiveRoomSinceUtc { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// When the chat flood mute a room gave the player ends, null with none given. Not the
    /// session's: connecting again does not end it.
    /// </summary>
    public DateTime? ChatFloodMutedUntilUtc { get; set; }

    /// <summary>The rooms the player watches for a plugin, besides the one they are in.</summary>
    public Dictionary<RoomId, WatchedRoom> Watches { get; } = [];

    /// <summary>
    /// The room the player watches from its line, as its spectator, while their pending entry
    /// waits in it; null otherwise.
    /// </summary>
    public SpectatedRoom? Spectating { get; set; }

    /// <summary>Composers waiting for the session, in the order they were sent.</summary>
    public Queue<IComposer> OutgoingQueue { get; } = new();
    public bool IsProcessingQueue { get; set; }
}

/// <summary>
/// A room the player watches: for which plugin, in which envelope, until when, and the stream
/// subscription that brings its packets.
/// </summary>
internal sealed class WatchedRoom
{
    public required string Plugin { get; init; }
    public required PluginMessageComposer Envelope { get; set; }
    public required DateTime ExpiresAtUtc { get; set; }
    public StreamSubscriptionHandle<RoomOutboundSnapshot>? Subscription { get; set; }
    public RoomViewGate Gate { get; } = new();
}

/// <summary>
/// A room the player watches from its line, with no avatar in it: its packets reach the session
/// as they are, since the client's room session is that room (<c>PlayerPresenceGrain.Queue</c>).
/// </summary>
internal sealed class SpectatedRoom(RoomId roomId)
{
    public RoomId RoomId { get; } = roomId;
    public StreamSubscriptionHandle<RoomOutboundSnapshot>? Subscription { get; set; }
    public RoomViewGate Gate { get; } = new();
}

/// <summary>
/// A room's publishes around the first view of it, which is taken once its stream is
/// subscribed: those that arrive while the view is on its way wait for it, and those it already
/// shows are dropped. A watch and a spectator's watch start the same way.
/// </summary>
internal sealed class RoomViewGate
{
    /// <summary>
    /// The room's publishes that arrive while its first view is on its way, held until the view
    /// is queued; null once it is.
    /// </summary>
    private List<RoomOutboundSnapshot>? _awaitingView = [];

    /// <summary>
    /// The last publish the first view already shows: one up to it that arrives late is dropped.
    /// Null once a later one has arrived, after which every publish is the room's next.
    /// </summary>
    private long? _shownUpTo;

    /// <summary>
    /// Whether the publish is to be shown now: not while the view is on its way (it is kept for
    /// <see cref="Open"/>), nor when the view already shows it.
    /// </summary>
    public bool Admit(RoomOutboundSnapshot item)
    {
        if (_awaitingView is { } waiting)
        {
            waiting.Add(item);

            return false;
        }

        // Publishes are numbered in the room's turns and arrive in that order, so the first one
        // past the view's is the end of those it showed.
        if (_shownUpTo is { } shown)
        {
            if (item.Sequence <= shown)
                return false;

            _shownUpTo = null;
        }

        return true;
    }

    /// <summary>
    /// The view showing the room up to its publish <paramref name="sequence"/> is queued: the
    /// publishes that arrived meanwhile, in order, each still to go through <see cref="Admit"/>.
    /// </summary>
    public List<RoomOutboundSnapshot> Open(long sequence)
    {
        var arrived = _awaitingView ?? [];

        _awaitingView = null;
        _shownUpTo = sequence;

        return arrived;
    }
}
