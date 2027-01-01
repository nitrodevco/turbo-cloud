using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;

/// <summary>
/// The furni snapshot the "match snapshot" condition and "match to snapshot" action keep: the
/// state, rotation, position and altitude of every picked item at the moment the box was saved.
/// Stored beside the wired data in the item extra data.
/// </summary>
public abstract partial class FurnitureWiredLogic
{
    /// <summary>
    /// Set by the boxes that compare against a saved snapshot. The base then captures the picked
    /// furni on every save and drops the snapshot when the box is picked up, so an action and a
    /// condition (which share no other base) do not each repeat that lifecycle.
    /// </summary>
    protected virtual bool KeepsFurniSnapshot => false;

    /// <summary>
    /// Set by the boxes that also remember the picked wall items (Match Snapshot restores one,
    /// official client capture 2026-10-24T17-49-51, W1 lab action.3.B11, 2/2). Every box that
    /// keeps a snapshot and lets a wall item be picked sets it: State Updated and Furni Matches
    /// took the pick and kept nothing of it, so one never fired for it and the other passed
    /// whatever it did. Kept in a section
    /// of its own, so the boxes that copy or compare floor furni never meet a wall item there.
    /// </summary>
    protected virtual bool KeepsWallSnapshot => false;

    // The two snapshots as last read. A read parses the section out of the box's extra data,
    // and that document is parsed afresh after every change to it, a flash of the box included:
    // State Updated read its snapshot on every state event in the room and Furni Matches on every
    // run of its stack. Dropped whenever the box writes a snapshot or loads.
    private Dictionary<int, WiredFurniSnapshotEntry>? _furniSnapshot;
    private Dictionary<int, WiredWallSnapshotEntry>? _wallSnapshot;
    private Dictionary<int, List<WiredFurniSnapshotEntry>>? _furniSnapshotByDefinition;
    private Dictionary<int, List<WiredWallSnapshotEntry>>? _wallSnapshotByDefinition;

    // The room's furni version the snapshots were last checked against the picks at.
    private long _snapshotItemsVersion = -1;

    private void ForgetReadSnapshots()
    {
        _furniSnapshot = null;
        _wallSnapshot = null;
        _furniSnapshotByDefinition = null;
        _wallSnapshotByDefinition = null;
        _snapshotItemsVersion = -1;
    }

    /// <summary>
    /// The snapshots a run that kept the box as it was reads, less the furni gone since: those of
    /// the save made meanwhile are not its own.
    /// </summary>
    private void UseHeldSnapshots(WiredHeldConfig held)
    {
        var picks = GetStuffIds();

        _furniSnapshot = held.FurniSnapshot?.Where(x => picks.Contains(x.Key)).ToDictionary();
        _wallSnapshot = held.WallSnapshot?.Where(x => picks.Contains(x.Key)).ToDictionary();
    }

    /// <summary>The wall snapshot. Read-only: the dictionary is shared between reads.</summary>
    protected Dictionary<int, WiredWallSnapshotEntry> GetWallSnapshot()
    {
        DropEntriesOfFurniNoLongerPicked();

        return _wallSnapshot ??= FurnitureExtraDataSections.Read<
            Dictionary<int, WiredWallSnapshotEntry>
        >(_ctx.RoomObject.ExtraData, WiredWallSnapshotEntry.SECTION, Logger) ?? [];
    }

    /// <summary>The furni snapshot. Read-only: the dictionary is shared between reads.</summary>
    protected Dictionary<int, WiredFurniSnapshotEntry> GetFurniSnapshot()
    {
        DropEntriesOfFurniNoLongerPicked();

        return _furniSnapshot ??= FurnitureExtraDataSections.Read<
            Dictionary<int, WiredFurniSnapshotEntry>
        >(_ctx.RoomObject.ExtraData, WiredFurniSnapshotEntry.SECTION, Logger) ?? [];
    }

    /// <summary>
    /// A furni that leaves the room leaves the box's picks (<see cref="GetStuffIds"/>), and its
    /// snapshot entry goes with it: what it was saved as no longer counts for the furni of its
    /// type either. Asked before every snapshot read and worked out only when the room's furni
    /// have changed since; the stored sections are rewritten, so the entry is gone for good.
    /// </summary>
    private void DropEntriesOfFurniNoLongerPicked()
    {
        // The stored sections are the saved box's, not the held one's: dropping what the held picks
        // do not name lost the entries of the furni picked since.
        if (_runsHeldConfig)
            return;

        var itemsVersion = FurniModule.ItemsVersion;

        if (itemsVersion == _snapshotItemsVersion)
            return;

        var picks = GetStuffIds();

        DropEntriesOutside<WiredFurniSnapshotEntry>(WiredFurniSnapshotEntry.SECTION, picks);

        if (KeepsWallSnapshot)
            DropEntriesOutside<WiredWallSnapshotEntry>(WiredWallSnapshotEntry.SECTION, picks);

        _snapshotItemsVersion = itemsVersion;
    }

    private void DropEntriesOutside<TEntry>(string section, List<int> picks)
    {
        var stored = FurnitureExtraDataSections.Read<Dictionary<int, TEntry>>(
            _ctx.RoomObject.ExtraData,
            section,
            Logger
        );

        if (stored is null || stored.Keys.All(picks.Contains))
            return;

        _ctx.RoomObject.ExtraData.UpdateSection(
            section,
            stored.Where(x => picks.Contains(x.Key)).ToDictionary()
        );
        ForgetReadSnapshots();
    }

    /// <summary>
    /// The furni snapshot by furni type: for each definition id, the entries of every picked
    /// furni of that type, in the order they were picked. The snapshot is stored once, by furni
    /// id with the definition in each entry; this is that map turned around, for a box whose
    /// furni come from a selector, a trigger or a signal and so are not the picked ones. An entry
    /// saved before the definition was recorded takes it from its furni while that is still in
    /// the room. Read-only: the dictionary is shared between reads.
    /// </summary>
    protected Dictionary<int, List<WiredFurniSnapshotEntry>> GetFurniSnapshotByDefinition() =>
        _furniSnapshotByDefinition ??= ByDefinition(GetFurniSnapshot(), x => x.DefinitionId);

    /// <summary>The wall snapshot by furni type, as <see cref="GetFurniSnapshotByDefinition"/>.</summary>
    protected Dictionary<int, List<WiredWallSnapshotEntry>> GetWallSnapshotByDefinition() =>
        _wallSnapshotByDefinition ??= ByDefinition(GetWallSnapshot(), x => x.DefinitionId);

    private Dictionary<int, List<TEntry>> ByDefinition<TEntry>(
        Dictionary<int, TEntry> snapshot,
        Func<TEntry, int> definitionOf
    )
    {
        var byDefinition = new Dictionary<int, List<TEntry>>();

        foreach (var (itemId, entry) in snapshot)
        {
            var definitionId = definitionOf(entry);

            if (definitionId <= 0 && FurniModule.TryGetItem(itemId, out var item))
                definitionId = item.Definition.Id;

            if (definitionId <= 0)
                continue;

            if (!byDefinition.TryGetValue(definitionId, out var entries))
                byDefinition[definitionId] = entries = [];

            entries.Add(entry);
        }

        return byDefinition;
    }

    /// <summary>
    /// The snapshot entry a furni of a box's selection is held to: its own when the box takes
    /// the furni it picked (<paramref name="ownEntries"/>) and picked this one, otherwise that of
    /// a picked furni of its type, one at random when several were picked. False for a furni of
    /// a type nobody picked.
    /// </summary>
    protected static bool TryChooseSnapshotEntry<TEntry>(
        IRoomItem item,
        bool ownEntries,
        Dictionary<int, TEntry> snapshot,
        Dictionary<int, List<TEntry>> byDefinition,
        [NotNullWhen(true)] out TEntry? entry
    )
        where TEntry : class
    {
        if (ownEntries && snapshot.TryGetValue(item.ObjectId, out entry))
            return true;

        if (byDefinition.TryGetValue(item.Definition.Id, out var options))
        {
            entry = options[Random.Shared.Next(options.Count)];

            return true;
        }

        entry = null;

        return false;
    }

    /// <summary>
    /// The state a picked furni had when the box was saved, on the floor or (for a box that
    /// <see cref="KeepsWallSnapshot"/>) on the wall; false for one the box has no snapshot of.
    /// </summary>
    protected bool TryGetSnapshotState(int itemId, out int state)
    {
        if (GetFurniSnapshot().TryGetValue(itemId, out var floor))
        {
            state = floor.State;

            return true;
        }

        if (KeepsWallSnapshot && GetWallSnapshot().TryGetValue(itemId, out var wall))
        {
            state = wall.State;

            return true;
        }

        state = 0;

        return false;
    }

    /// <summary>
    /// Whether a furni is in a state the snapshot holds for it: its own saved state when the box
    /// takes the furni it picked (<paramref name="ownEntries"/>) and picked this one, otherwise
    /// the saved state of any picked furni of its type.
    /// </summary>
    protected bool IsInSnapshotState(IRoomItem item, bool ownEntries)
    {
        var state = item.Logic.GetState();

        if (ownEntries && TryGetSnapshotState(item.ObjectId, out var saved))
            return state == saved;

        if (item is IRoomWallItem)
            return KeepsWallSnapshot
                && GetWallSnapshotByDefinition().TryGetValue(item.Definition.Id, out var onWall)
                && onWall.Exists(x => x.State == state);

        return GetFurniSnapshotByDefinition().TryGetValue(item.Definition.Id, out var onFloor)
            && onFloor.Exists(x => x.State == state);
    }

    /// <summary>How <paramref name="item"/> stands now, as a snapshot keeps it.</summary>
    protected static WiredFurniSnapshotEntry EntryOf(IRoomFloorItem item) =>
        new(
            item.Logic.GetState(),
            (int)item.Rotation,
            item.X,
            item.Y,
            item.Z.ToInt(),
            item.Definition.Id
        );

    /// <summary>How a wall item stands now, as a wall snapshot keeps it.</summary>
    protected static WiredWallSnapshotEntry EntryOf(IRoomWallItem item) =>
        new(
            item.Logic.GetState(),
            item.X,
            item.Y,
            item.WallOffset,
            (int)item.Z.Value,
            (int)item.Rotation,
            item.Definition.Id
        );

    /// <summary>Captures the picked items as they stand now.</summary>
    private void CaptureFurniSnapshot(IEnumerable<int> itemIds)
    {
        var snapshot = new Dictionary<int, WiredFurniSnapshotEntry>();

        foreach (var itemId in itemIds)
        {
            if (!TryGetFloorItem(itemId, out var item))
                continue;

            snapshot[itemId] = EntryOf(item);
        }

        _ctx.RoomObject.ExtraData.UpdateSection(WiredFurniSnapshotEntry.SECTION, snapshot);
        ForgetReadSnapshots();

        if (KeepsWallSnapshot)
            CaptureWallSnapshot(itemIds);
    }

    private void CaptureWallSnapshot(IEnumerable<int> itemIds)
    {
        var snapshot = new Dictionary<int, WiredWallSnapshotEntry>();

        foreach (var itemId in itemIds)
        {
            if (!FurniModule.TryGetItem(itemId, out var found) || found is not IRoomWallItem item)
                continue;

            snapshot[itemId] = EntryOf(item);
        }

        _ctx.RoomObject.ExtraData.UpdateSection(WiredWallSnapshotEntry.SECTION, snapshot);
        ForgetReadSnapshots();
    }

    /// <summary>
    /// The editor's "apply furni to set conditions" button: remembers the picked furni as they
    /// stand right now, so a player can arrange them and store that without opening the box and
    /// saving it again. False for a box that keeps no snapshot; the client offers the button
    /// only on the boxes that do.
    /// </summary>
    public bool ApplyFurniSnapshot()
    {
        if (!KeepsFurniSnapshot)
            return false;

        // Writing the section marks the item dirty, so the new snapshot is persisted.
        CaptureFurniSnapshot(GetStuffIds());
        InvalidateSnapshot();

        return true;
    }

    /// <summary>
    /// The snapshot as Habbo writes it into the box's text for the editor: one
    /// "id,state,rotation,x,y,altitude" entry per furni (altitude in hundredths) joined by ";",
    /// with "N" for each part the box leaves out (position: x and y both). Official client
    /// capture 2026-10-24: "2147418140,1,0,6,8,0;2147418135,0,0,8,9,0", state only
    /// "2147418135,0,N,N,N,N". The entries follow the picks as saved (inference: the recorded
    /// picks were sent in that order). Empty without a snapshot, as a fresh box opens.
    /// </summary>
    protected string FormatFurniSnapshot(
        bool state = true,
        bool rotation = true,
        bool position = true,
        bool altitude = true
    )
    {
        static string Part(bool kept, int value) =>
            kept ? value.ToString(CultureInfo.InvariantCulture) : "N";

        return string.Join(
            ';',
            GetFurniSnapshot()
                .Select(x =>
                    string.Join(
                        ',',
                        WiredFurniIds.ToClient(FurniModule, [x.Key])[0],
                        Part(state, x.Value.State),
                        Part(rotation, x.Value.Rotation),
                        Part(position, x.Value.X),
                        Part(position, x.Value.Y),
                        Part(altitude, x.Value.Z)
                    )
                )
        );
    }

    private void DeleteFurniSnapshot()
    {
        ForgetReadSnapshots();
        _ctx.RoomObject.ExtraData.DeleteSection(WiredFurniSnapshotEntry.SECTION);

        if (KeepsWallSnapshot)
            _ctx.RoomObject.ExtraData.DeleteSection(WiredWallSnapshotEntry.SECTION);
    }
}
