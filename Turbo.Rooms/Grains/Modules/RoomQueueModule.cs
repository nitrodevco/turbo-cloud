using System;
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
/// them (<see cref="Configuration.RoomConfig.QueueHeldPlaceMs"/>), and they arrive the way they
/// came to the door (the entry they were forwarded with): a blind waiter is forwarded into the
/// room, a spectator walks in where they stand. Their presences are told, never awaited: a
/// presence awaits this room to make the avatar. Nothing is persisted; the line goes with the
/// room.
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

    /// <summary>Whether the player watches the room from its line.</summary>
    public bool IsSpectating(PlayerId playerId) => Find(playerId) is { IsSpectating: true };

    /// <summary>
    /// Whether the place held for the player is one they walk into from watching the room, and
    /// the way they came to its door. False once it was taken from them (a ban, the room closing)
    /// or ran out.
    /// </summary>
    public bool WalksInFromSpectating(PlayerId playerId, out RoomEntrySnapshot entry)
    {
        entry = RoomEntrySnapshot.Default;

        if (
            !State.HeldPlaces.TryGetValue(playerId, out var place)
            || !place.FromSpectating
            || place.ExpiresAtMs <= NowMs()
        )
            return false;

        entry = place.Entry;

        return true;
    }

    /// <summary>
    /// The player stands here and is about to walk in again (a reload, a forward to this room).
    /// In a full room their place is held through the moment their avatar is gone, so the line,
    /// or anyone at the door, is not given the place they come straight back to.
    /// </summary>
    public void HoldForReentry(PlayerId playerId)
    {
        if (!State.AvatarsByPlayerId.ContainsKey(playerId) || !IsFull())
            return;

        State.HeldPlaces[playerId] = new(
            NowMs() + RoomConfig.QueueHeldPlaceMs,
            RoomEntrySnapshot.Default,
            FromSpectating: false
        );
    }

    /// <inheritdoc cref="Primitives.Rooms.Grains.IRoomGrain.JoinQueueAsync"/>
    public async Task<bool> JoinAsync(
        PlayerId playerId,
        string? password,
        RoomEntrySnapshot arrival,
        CancellationToken ct
    )
    {
        // Their turn came while their client asked for the room again: the place is theirs, and
        // they are sent in for it, through the door, since the client that asks again shows
        // nothing it watched.
        if (State.HeldPlaces.TryGetValue(playerId, out var held) && held.ExpiresAtMs > NowMs())
        {
            State.HeldPlaces[playerId] = held with { FromSpectating = false };
            Forward(playerId, held.Entry);

            return true;
        }

        var entry = Find(playerId);

        if (entry is null)
        {
            if (State.Queue.Count >= RoomConfig.QueueMaxLength)
                return false;

            entry = new RoomQueueEntry { PlayerId = playerId };
            State.Queue.Add(entry);
        }

        entry.Password = password;
        entry.Arrival = arrival;
        entry.IsSpectating = false;

        SendStatus(entry, State.Queue.IndexOf(entry));

        // A place freed while they were on their way to the door, and nobody else waits for it.
        await AdmitAsync(ct);

        return true;
    }

    /// <inheritdoc cref="Primitives.Rooms.Grains.IRoomGrain.ChangeQueueAsync"/>
    public bool Change(PlayerId playerId, RoomQueueTargetType target)
    {
        var index = IndexOf(playerId);

        // Their turn came, or they left, while the window was closed.
        if (index < 0)
            return false;

        var entry = State.Queue[index];

        switch (target)
        {
            // Asked only: the place is taken in the turn that shows them the room
            // (StartSpectating), once their presence holds the room's stream, so their turn never
            // finds them half way between waiting blind and watching.
            case RoomQueueTargetType.Spectator when !entry.IsSpectating && HasSpectatorPlace():
                return true;

            // No place to watch from: they keep waiting blind, and are told so. Never a
            // CantConnect, which the client answers by leaving the line.
            case RoomQueueTargetType.Spectator:
            // The window offers a spectator only "back to the visitors' line", and the client has
            // no message that ends a watch without giving them an avatar: they keep watching, in
            // the same place.
            case RoomQueueTargetType.Visitor:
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
        SendStatus(entry, index);

        return false;
    }

    /// <summary>
    /// Takes a spectator's place for a player waiting blind, if one is still free: true when
    /// they watch the room from now on. Otherwise they are told again where they stand.
    /// </summary>
    public bool StartSpectating(PlayerId playerId)
    {
        var index = IndexOf(playerId);

        if (index < 0)
            return false;

        var entry = State.Queue[index];

        if (entry.IsSpectating)
            return true;

        if (!HasSpectatorPlace())
        {
            SendStatus(entry, index);

            return false;
        }

        entry.IsSpectating = true;

        return true;
    }

    /// <inheritdoc cref="Primitives.Rooms.Grains.IRoomGrain.LeaveQueueAsync"/>
    public async Task LeaveAsync(PlayerId playerId, CancellationToken ct)
    {
        if (!Remove(playerId))
            return;

        await AdmitAsync(ct);
    }

    /// <summary>
    /// The player walks in: out of the line if they still were in it, and the place held for
    /// them is theirs now. One whose held place was only on the way to it frees nothing, so a
    /// place the line can have now (a reload held one) goes to it.
    /// </summary>
    public async Task TakePlaceAsync(PlayerId playerId, CancellationToken ct)
    {
        Remove(playerId);

        await AdmitAsync(ct);
    }

    /// <summary>
    /// A place may have freed (an avatar left, a held place was given back or ran out, the room
    /// takes more visitors): the head of the line gets it, as many as there are places. Each is
    /// asked the door again first; one it no longer lets in leaves the line, told so. The place
    /// is held for them; a spectator is told to walk in, anyone else is forwarded into the room.
    /// At most the whole line is asked, once each.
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
                entry.Arrival,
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
                Forward(entry.PlayerId, entry.Arrival);
        }

        if (moved)
            SendStatuses(0);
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
    /// Takes a player the room no longer lets in (banned) out of the line and their held place
    /// away, told so, and gives the place to the next.
    /// </summary>
    public async Task RefuseAsync(PlayerId playerId, CancellationToken ct)
    {
        if (!Remove(playerId))
            return;

        TellLeft(playerId, refused: true);

        await AdmitAsync(ct);
    }

    /// <summary>
    /// Takes the player out of the line and their held place away, told the room closed: their
    /// walk in could not be made.
    /// </summary>
    public async Task SendAwayAsync(PlayerId playerId, CancellationToken ct)
    {
        if (!Remove(playerId))
            return;

        TellLeft(playerId, refused: false);

        await AdmitAsync(ct);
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

    /// <summary>
    /// Tells the player where they stand. Told, not awaited: a status that is lost is replaced by
    /// the next, and the room's turn (the tick among them) never waits on a presence.
    /// </summary>
    private void SendStatus(RoomQueueEntry entry, int ahead) =>
        GrainFactory
            .SendComposerToPlayerAsync(
                entry.PlayerId,
                StatusOf(entry, ahead),
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "tell player {PlayerId} their place in the line of room {RoomId}",
                entry.PlayerId,
                _roomGrain.RoomId
            );

    /// <summary>Everyone from <paramref name="fromIndex"/> back moved up: each is told where they stand now.</summary>
    private void SendStatuses(int fromIndex)
    {
        for (var i = fromIndex; i < State.Queue.Count; i++)
            SendStatus(State.Queue[i], i);
    }

    /// <summary>
    /// Takes the player out of the line, telling those behind them, and their held place away.
    /// False when they were in neither.
    /// </summary>
    private bool Remove(PlayerId playerId)
    {
        var held = State.HeldPlaces.Remove(playerId);
        var index = IndexOf(playerId);

        if (index < 0)
            return held;

        State.Queue.RemoveAt(index);
        SendStatuses(index);

        return true;
    }

    /// <summary>Sends the player into the room for their place, the way they came to its door.</summary>
    private void Forward(PlayerId playerId, RoomEntrySnapshot arrival) =>
        GrainFactory
            .ForwardPlayerToRoomAsync(playerId, _roomGrain.RoomId, arrival, CancellationToken.None)
            .LogAndForget(
                Logger,
                "forward player {PlayerId} from the line into room {RoomId}",
                playerId,
                _roomGrain.RoomId
            );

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
                    entry.Arrival.PassesDoor,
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

    /// <summary>
    /// Whether one more may watch: the line's spectators and those walking in from watching, who
    /// watch until their avatar is made, count.
    /// </summary>
    private bool HasSpectatorPlace() =>
        State.Queue.Count(x => x.IsSpectating)
            + State.HeldPlaces.Values.Count(x => x.FromSpectating)
        < RoomConfig.QueueMaxSpectators;

    private RoomQueueEntry? Find(PlayerId playerId) =>
        State.Queue.FirstOrDefault(x => x.PlayerId == playerId);

    private int IndexOf(PlayerId playerId) => State.Queue.FindIndex(x => x.PlayerId == playerId);
}
