using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Rooms.Wired;

/// <summary>
/// The movements of one run of a stack's effects, held while they run and told to the room once
/// they have, in one WiredMovements, one move per furni, wall item and user (official client
/// capture, WIN63-202610201032: two move and two rotate effects on one sofa sent one
/// WiredMovements per firing, never one per effect; 2026-10-03: a walk tile moved with the user
/// it carried, both in one packet). The room sees the effects' moves of a furni as one, from
/// where it stood to where they leave it, facing the way they leave it, also with "Execute In
/// Order" (official client capture 2026-10-25T00-59-45, W1 lab addon.17.X1: two Move and Rotate
/// +x on one block sent 7,7 -> 9,7, 3/3 with the add-on and 3/3 without). With the add-on a step
/// that only turns the furni ends what was held of it, so the room sees only what comes after
/// the last turn: of move, turn, move, turn only the turn, as a plain update, and of move, turn,
/// move the last move from where the one before it left the furni (2026-10-22, two move and two
/// rotate effects on one sofa). That the turn is what makes the difference is inferred: it is
/// the one rule that fits both captures. A furni left on the tile it stood on was only turned: that is a plain update of it
/// (<see cref="PlainUpdates"/>), with or without the add-on (official client capture,
/// 2026-10-22T22-02-10: one rotate effect 6/6, and two rotates picked by the random add-on 1/1).
/// Wall items and users are held the same way as furni (inferred: a carried user's move has to
/// match its furni's); a user's turns, the last one each. With "no animation" every furni move is
/// a plain update, and only the users it carried go out as movements (official client capture
/// 2026-10-24, W1 lab addon.6.R1 3/3, addon.6.R5 2/2).
/// </summary>
internal sealed class WiredHeldMoves(bool inOrder, bool instant = false)
{
    private readonly ByObject<WiredFloorItemMovementSnapshot> _floorMoves = new(static x =>
        x.ObjectId
    );
    private readonly ByObject<WiredWallItemMovementSnapshot> _wallMoves = new(static x =>
        x.ObjectId
    );
    private readonly ByObject<WiredUserMovementSnapshot> _userMoves = new(static x => x.ObjectId);
    private readonly ByObject<WiredUserDirectionSnapshot> _userDirections = new(static x =>
        x.ObjectId
    );

    /// <summary>The furni moves to send, one per furni, in the order the furni first moved.</summary>
    public IEnumerable<WiredFloorItemMovementSnapshot> FloorMoves
    {
        get
        {
            foreach (var move in _floorMoves.Items)
            {
                if (!IsPlainUpdate(move))
                    yield return move;
            }
        }
    }

    public IEnumerable<WiredWallItemMovementSnapshot> WallMoves => _wallMoves.Items;

    public IEnumerable<WiredUserMovementSnapshot> UserMoves => _userMoves.Items;

    public IEnumerable<WiredUserDirectionSnapshot> UserDirections => _userDirections.Items;

    /// <summary>
    /// The furni told with a plain update instead: the ones the moves left on their own tile, only
    /// turned, and with "no animation" all of them.
    /// </summary>
    public IEnumerable<RoomObjectId> PlainUpdates
    {
        get
        {
            foreach (var move in _floorMoves.Items)
            {
                if (IsPlainUpdate(move))
                    yield return move.ObjectId;
            }
        }
    }

    public bool IsEmpty =>
        _floorMoves.Count == 0
        && _wallMoves.Count == 0
        && _userMoves.Count == 0
        && _userDirections.Count == 0;

    /// <summary>Takes an effect's movements in, leaving its lists empty.</summary>
    public void Hold(
        List<WiredFloorItemMovementSnapshot> floorMoves,
        List<WiredWallItemMovementSnapshot> wallMoves,
        List<WiredUserMovementSnapshot> userMoves,
        List<WiredUserDirectionSnapshot> userDirections
    )
    {
        foreach (var move in floorMoves)
            Hold(
                _floorMoves,
                move,
                static (move, held) =>
                    move with
                    {
                        SourceX = held.SourceX,
                        SourceY = held.SourceY,
                        SourceZ = held.SourceZ,
                    },
                static x =>
                    x.SourceX == x.TargetX && x.SourceY == x.TargetY && x.SourceZ == x.TargetZ
            );

        foreach (var move in wallMoves)
            Hold(
                _wallMoves,
                move,
                static (move, held) =>
                    move with
                    {
                        SourceX = held.SourceX,
                        SourceY = held.SourceY,
                        SourceOffsetX = held.SourceOffsetX,
                        SourceOffsetY = held.SourceOffsetY,
                    },
                static x =>
                    x.SourceX == x.TargetX
                    && x.SourceY == x.TargetY
                    && x.SourceOffsetX == x.TargetOffsetX
                    && x.SourceOffsetY == x.TargetOffsetY
            );

        foreach (var move in userMoves)
            Hold(
                _userMoves,
                move,
                static (move, held) =>
                    move with
                    {
                        SourceX = held.SourceX,
                        SourceY = held.SourceY,
                        SourceZ = held.SourceZ,
                    },
                static x =>
                    x.SourceX == x.TargetX && x.SourceY == x.TargetY && x.SourceZ == x.TargetZ
            );

        foreach (var direction in userDirections)
            _userDirections.Set(direction);

        floorMoves.Clear();
        wallMoves.Clear();
        userMoves.Clear();
        userDirections.Clear();
    }

    public void Clear()
    {
        _floorMoves.Clear();
        _wallMoves.Clear();
        _userMoves.Clear();
        _userDirections.Clear();
    }

    /// <summary>
    /// Holds <paramref name="move"/> as the object's earlier move carried on to where this one
    /// leaves it (<paramref name="fromHeld"/>); in order, a step that only turns it
    /// (<paramref name="isTurnOnly"/>) and the step after one take the earlier move's place.
    /// </summary>
    private void Hold<T>(ByObject<T> held, T move, Func<T, T, T> fromHeld, Func<T, bool> isTurnOnly)
        where T : class
    {
        if (!held.TryGet(move, out var earlier))
        {
            held.Set(move);

            return;
        }

        if (inOrder && (isTurnOnly(move) || isTurnOnly(earlier)))
        {
            held.MoveToEnd(move);

            return;
        }

        held.Set(fromHeld(move, earlier));
    }

    private bool IsPlainUpdate(WiredFloorItemMovementSnapshot move) =>
        instant
        || move.SourceX == move.TargetX
            && move.SourceY == move.TargetY
            && move.SourceZ == move.TargetZ;

    /// <summary>
    /// One held entry per object, in the order the objects were first held, found by object id
    /// at once: each move of an effect on many furni used to look its furni up with a walk of
    /// the list, so an effect moving a few hundred furni compared tens of thousands of entries.
    /// An entry that goes to the end leaves a gap behind it, skipped when the entries are read.
    /// </summary>
    private sealed class ByObject<T>(Func<T, RoomObjectId> objectIdOf)
        where T : class
    {
        private readonly List<T?> _entries = [];
        private readonly Dictionary<RoomObjectId, int> _indexById = [];

        public int Count => _indexById.Count;

        public IEnumerable<T> Items
        {
            get
            {
                foreach (var entry in _entries)
                {
                    if (entry is not null)
                        yield return entry;
                }
            }
        }

        /// <summary>The entry held for the object <paramref name="move"/> is of, if any.</summary>
        public bool TryGet(T move, [NotNullWhen(true)] out T? held)
        {
            held = _indexById.TryGetValue(objectIdOf(move), out var index) ? _entries[index] : null;

            return held is not null;
        }

        /// <summary>Holds <paramref name="entry"/> in its object's place, or last for a new object.</summary>
        public void Set(T entry)
        {
            var objectId = objectIdOf(entry);

            if (_indexById.TryGetValue(objectId, out var index))
            {
                _entries[index] = entry;

                return;
            }

            _indexById[objectId] = _entries.Count;
            _entries.Add(entry);
        }

        /// <summary>Holds <paramref name="entry"/> last, in place of what its object held before.</summary>
        public void MoveToEnd(T entry)
        {
            var objectId = objectIdOf(entry);

            if (_indexById.TryGetValue(objectId, out var index))
                _entries[index] = null;

            _indexById[objectId] = _entries.Count;
            _entries.Add(entry);
        }

        public void Clear()
        {
            _entries.Clear();
            _indexById.Clear();
        }
    }
}
