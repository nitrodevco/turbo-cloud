using System.Collections.Generic;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Rooms.Wired;

namespace Turbo.Rooms.Wired;

/// <summary>
/// A box as it was saved when a run started waiting for it, kept through a later save: its
/// configuration, and the furni snapshots of a box that has them.
/// </summary>
internal sealed record WiredHeldConfig(
    IWiredData Data,
    Dictionary<int, WiredFurniSnapshotEntry>? FurniSnapshot,
    Dictionary<int, WiredWallSnapshotEntry>? WallSnapshot
);
