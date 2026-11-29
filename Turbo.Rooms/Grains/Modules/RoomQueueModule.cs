using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Rooms.Grains.Modules;

/// <summary>
/// The room's line for a place (<c>docs/room-queue.md</c>). Whoever the room would let in but
/// for its being full (<see cref="RoomEntryAccessType.Queue"/>) waits here in arrival order,
/// blind or watching the room as a spectator (at most <see cref="Configuration.RoomConfig.QueueMaxSpectators"/>),
/// and is told where they stand (<see cref="RoomQueueStatusMessageComposer"/>) on joining, on every
/// change and whenever the line moves. A freed place goes to the head of the line and is held for
/// them (<see cref="Configuration.RoomConfig.QueueHeldPlaceMs"/>): a blind waiter is forwarded
/// into the room and comes in through its door, a spectator walks in where they stand. Their
/// presences are told, never awaited: a presence awaits this room to make the avatar. Nothing is
/// persisted; the line goes with the room.
/// </summary>
public sealed class RoomQueueModule(RoomGrain roomGrain) : RoomGrainComponent(roomGrain)
{
    /// <summary>Whether anyone waits or has a place held: the room stays loaded for them.</summary>
    public bool IsWaiting => State.Queue.Count > 0 || State.HeldPlaces.Count > 0;

    /// <summary>
    /// Whether the room has no place left: its visitors and the places held for the line fill it.
    /// A spectator takes none.
    /// </summary>
    public bool IsFull()
    {
        var max = State.RoomSnapshot.PlayersMax;

        if (max <= 0)
            return false;

        var now = NowMs();
        var held = State.HeldPlaces.Values.Count(x => x.ExpiresAtMs > now);

        return State.AvatarsByPlayerId.Count + held >= max;
    }

    /// <summary>Whether a place is held for the player: their turn came and it has not run out.</summary>
    public bool HasHeldPlace(PlayerId playerId) =>
        State.HeldPlaces.TryGetValue(playerId, out var place) && place.ExpiresAtMs > NowMs();

    /// <summary>
    /// Whether the player watches the room from its line, or is about to walk in from watching
    /// it (their turn came while their view of it was on its way).
    /// </summary>
    public bool IsSpectating(PlayerId playerId) =>
        Find(playerId) is { IsSpectating: true }
        || (State.HeldPlaces.TryGetValue(playerId, out var place) && place.FromSpectating);

    /// <inheritdoc cref="Primitives.Rooms.Grains.IRoomGrain.JoinQueueAsync"/>
    public async Task<bool> JoinAsync(
        PlayerId playerId,
        string? password,
        bool bypassDoor,
        CancellationToken ct
    )
    {
        var entry = Find(playerId);

        if (entry is null)
        {
            if (State.Queue.Count >= RoomConfig.QueueMaxLength)
                return false;

            entry = new RoomQueueEntry { PlayerId = playerId };
            State.Queue.Add(entry);
        }

        entry.Password = password;
        entry.BypassDoor = bypassDoor;
        entry.IsSpectating = false;

        await SendStatusAsync(entry, State.Queue.IndexOf(entry), ct);

        // A place freed while they were on their way to the door, and nobody else waits for it.
        await AdmitAsync(ct);

        return true;
    }

    /// <inheritdoc cref="Primitives.Rooms.Grains.IRoomGrain.ChangeQueueAsync"/>
    public async Task<bool> ChangeAsync(
        PlayerId playerId,
        RoomQueueTargetType target,
        CancellationToken ct
    )
    {
        var index = IndexOf(playerId);

        // Their turn came, or they left, while the window was closed.
        if (index < 0)
            return false;

        var entry = State.Queue[index];

        switch (target)
        {
            case RoomQueueTargetType.Spectator when !entry.IsSpectating:
                // No place to watch from: they keep waiting blind, and are told so. Never a
                // CantConnect, which the client answers by leaving the line.
                if (SpectatorCount() >= RoomConfig.QueueMaxSpectators)
                    break;

                entry.IsSpectating = true;

                // Where they stand comes with the room, after it (GetSpectatorView).
                return true;

            // The window offers a spectator only "back to the visitors' line", and the client has
            // no message that ends a watch without giving them an avatar: they keep watching, in
            // the same place.
            case RoomQueueTargetType.Visitor:
            case RoomQueueTargetType.Spectator:
                break;

            default:
                Logger.LogWarning(
                    "Player {PlayerId} asked room {RoomId} for queue target {Target}, which the client never sends",
                    playerId,
                    _roomGrain.RoomId,
                    target
                );
                break;
        }

        // The client closed the window on the press and opens it again only with this.
        await SendStatusAsync(entry, index, ct);

        return false;
    }

    /// <inheritdoc cref="Primitives.Rooms.Grains.IRoomGrain.LeaveQueueAsync"/>
    public async Task LeaveAsync(PlayerId playerId, CancellationToken ct)
    {
        if (State.HeldPlaces.Remove(playerId))
        {
            await AdmitAsync(ct);

            return;
        }

        var index = IndexOf(playerId);

        if (index < 0)
            return;

        State.Queue.RemoveAt(index);

        await SendStatusesAsync(index, ct);
    }

    /// <summary>
    /// The player walks in: out of the line if they still were in it, and the place held for
    /// them is theirs now. True when they walk in from watching the room, where they stand.
    /// </summary>
    public async Task<bool> TakePlaceAsync(PlayerId playerId, CancellationToken ct)
    {
        var fromSpectating =
            State.HeldPlaces.Remove(playerId, out var place) && place.FromSpectating;
        var index = IndexOf(playerId);

        if (index >= 0)
        {
            State.Queue.RemoveAt(index);

            await SendStatusesAsync(index, ct);
        }

        return fromSpectating;
    }

    /// <summary>
    /// A place may have freed (an avatar left, a held place was given back or ran out, the room
    /// takes more visitors): the head of the line gets it, as many as there are places. Each is
    /// asked the door again first; one it no longer lets in leaves the line, told so. The place
    /// is held for them; a spectator is told to walk in, anyone else is forwarded into the room.
    /// </summary>
    public async Task AdmitAsync(CancellationToken ct)
    {
        var moved = false;

        while (State.Queue.Count > 0 && !State.IsDeleting && !IsFull())
        {
            var entry = State.Queue[0];

            State.Queue.RemoveAt(0);
            moved = true;

            if (!await StillLetsInAsync(entry))
            {
                TellLeft(entry.PlayerId, refused: true);

                continue;
            }

            State.HeldPlaces[entry.PlayerId] = new(
                NowMs() + RoomConfig.QueueHeldPlaceMs,
                entry.IsSpectating
            );

            if (entry.IsSpectating)
                GrainFactory
                    .GetPlayerPresenceGrain(entry.PlayerId)
                    .EnterQueuedRoomAsync(
                        _roomGrain.RoomId,
                        State.RoomSnapshot.OwnerId,
                        CancellationToken.None
                    )
                    .LogAndForget(
                        Logger,
                        "let spectator {PlayerId} walk into room {RoomId}",
                        entry.PlayerId,
                        _roomGrain.RoomId
                    );
            else
                GrainFactory
                    .ForwardPlayerToRoomAsync(
                        entry.PlayerId,
                        _roomGrain.RoomId,
                        CancellationToken.None
                    )
                    .LogAndForget(
                        Logger,
                        "forward player {PlayerId} from the line into room {RoomId}",
                        entry.PlayerId,
                        _roomGrain.RoomId
                    );
        }

        if (moved)
            await SendStatusesAsync(0, ct);
    }

    /// <summary>
    /// Lets go of the held places that ran out, each player told they are out of the line, and
    /// gives the places to the next. The room's tick asks.
    /// </summary>
    public async Task ExpireHeldPlacesAsync(long nowMs, CancellationToken ct)
    {
        if (State.HeldPlaces.Count == 0)
            return;

        var expired = State
            .HeldPlaces.Where(x => x.Value.ExpiresAtMs <= nowMs)
            .Select(x => x.Key)
            .ToList();

        if (expired.Count == 0)
            return;

        foreach (var playerId in expired)
        {
            State.HeldPlaces.Remove(playerId);
            TellLeft(playerId, refused: false);
        }

        await AdmitAsync(ct);
    }

    /// <summary>
    /// Takes a player the room no longer lets in (banned) out of the line, or their held place
    /// away, told so, and gives the place to the next.
    /// </summary>
    public async Task RefuseAsync(PlayerId playerId, CancellationToken ct)
    {
        if (State.HeldPlaces.Remove(playerId))
        {
            TellLeft(playerId, refused: true);
            await AdmitAsync(ct);

            return;
        }

        var index = IndexOf(playerId);

        if (index < 0)
            return;

        State.Queue.RemoveAt(index);
        TellLeft(playerId, refused: true);

        await SendStatusesAsync(index, ct);
    }

    /// <summary>
    /// The room closes or unloads: everyone in the line and every held place goes, each told
    /// the room closed, as its visitors are.
    /// </summary>
    public void SendEveryoneAway()
    {
        var playerIds = State
            .Queue.Select(x => x.PlayerId)
            .Concat(State.HeldPlaces.Keys)
            .Distinct()
            .ToList();

        State.Queue.Clear();
        State.HeldPlaces.Clear();

        foreach (var playerId in playerIds)
            TellLeft(playerId, refused: false);
    }

    /// <summary>
    /// Where the player stands: both ways to wait, the one they wait in first (the client takes
    /// the first set as theirs), each with one lane counting who waits ahead of them, in one line
    /// whichever way each waits. Without spectator places there is only the visitors' set, and so
    /// nothing to change to.
    /// </summary>
    public RoomQueueStatusMessageComposer? GetStatus(PlayerId playerId)
    {
        var index = IndexOf(playerId);

        return index < 0 ? null : StatusOf(State.Queue[index], index);
    }

    private RoomQueueStatusMessageComposer StatusOf(RoomQueueEntry entry, int ahead)
    {
        var visitors = SetOf(RoomQueueCodes.VISITOR_SET, RoomQueueTargetType.Visitor, ahead);

        if (RoomConfig.QueueMaxSpectators <= 0)
            return new() { RoomId = _roomGrain.RoomId, Sets = [visitors] };

        var spectators = SetOf(RoomQueueCodes.SPECTATOR_SET, RoomQueueTargetType.Spectator, ahead);

        return new()
        {
            RoomId = _roomGrain.RoomId,
            Sets = entry.IsSpectating ? [spectators, visitors] : [visitors, spectators],
        };
    }

    private static RoomQueueSetSnapshot SetOf(string name, RoomQueueTargetType target, int ahead) =>
        new()
        {
            Name = name,
            Target = target,
            Lanes =
            [
                new RoomQueueLaneSnapshot { Type = RoomQueueCodes.NORMAL_LANE, Ahead = ahead },
            ],
        };

    private Task SendStatusAsync(RoomQueueEntry entry, int ahead, CancellationToken ct) =>
        GrainFactory.SendComposerToPlayerAsync(entry.PlayerId, StatusOf(entry, ahead), ct);

    /// <summary>Everyone from <paramref name="fromIndex"/> back moved up: each is told where they stand now.</summary>
    private Task SendStatusesAsync(int fromIndex, CancellationToken ct)
    {
        List<Task> sends = [];

        for (var i = fromIndex; i < State.Queue.Count; i++)
            sends.Add(SendStatusAsync(State.Queue[i], i, ct));

        return Task.WhenAll(sends);
    }

    /// <summary>
    /// Whether the room still lets the player in now their turn has come: the same entry checks,
    /// with the door they came through, but for the room being full. A check that fails keeps
    /// them out rather than in.
    /// </summary>
    private async Task<bool> StillLetsInAsync(RoomQueueEntry entry)
    {
        try
        {
            return await EntryModule.CheckAccessAsync(
                    entry.PlayerId,
                    entry.Password,
                    entry.BypassDoor,
                    ignoreCapacity: true
                ) == RoomEntryAccessType.Allowed;
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to check the entry of player {PlayerId} from the line of room {RoomId}",
                entry.PlayerId,
                _roomGrain.RoomId
            );

            return false;
        }
    }

    /// <summary>
    /// Tells the player's presence the room let them go from its line. Told, not awaited: the
    /// presence may itself be waiting on this room.
    /// </summary>
    private void TellLeft(PlayerId playerId, bool refused) =>
        GrainFactory
            .GetPlayerPresenceGrain(playerId)
            .OnLeftRoomQueueAsync(_roomGrain.RoomId, refused, CancellationToken.None)
            .LogAndForget(
                Logger,
                "tell player {PlayerId} they left the line of room {RoomId}",
                playerId,
                _roomGrain.RoomId
            );

    private int SpectatorCount() => State.Queue.Count(x => x.IsSpectating);

    private RoomQueueEntry? Find(PlayerId playerId) =>
        State.Queue.FirstOrDefault(x => x.PlayerId == playerId);

    private int IndexOf(PlayerId playerId) => State.Queue.FindIndex(x => x.PlayerId == playerId);
}
