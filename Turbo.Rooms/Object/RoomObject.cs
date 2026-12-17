using System;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Rooms.Object;

public abstract class RoomObject : IRoomObject
{
    public required RoomObjectId ObjectId { get; init; } = -1;

    public int X { get; protected set; }
    public int Y { get; protected set; }
    public Altitude Z { get; protected set; }
    public Rotation Rotation { get; protected set; }
    public bool IsDirty => _dirty;

    protected Action<RoomObjectId>? _onSnapshotChanged;
    protected bool _dirty = true;

    public void SetAction(Action<RoomObjectId>? onSnapshotChanged)
    {
        _onSnapshotChanged = onSnapshotChanged;
    }

    public void MarkDirty()
    {
        _dirty = true;
        _onSnapshotChanged?.Invoke(ObjectId);
    }

    public virtual void SetPosition(int x, int y)
    {
        if (X == x && Y == y)
            return;

        X = x;
        Y = y;

        MarkDirty();
    }

    public virtual void SetPositionZ(Altitude z)
    {
        z = Math.Round(z, 2);

        if (Z == z)
            return;

        Z = z;

        MarkDirty();
    }

    public virtual void SetRotation(Rotation rot)
    {
        if (Rotation == rot)
            return;

        Rotation = rot;

        MarkDirty();
    }
}
