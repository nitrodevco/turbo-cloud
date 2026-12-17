using Turbo.Furniture;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Object.Logic.Furniture;
using Turbo.Primitives.Rooms.Snapshots.Furniture;

namespace Turbo.Rooms.Object.Furniture;

public abstract class RoomItem<TSelf, TLogic, TContext>
    : RoomObject,
        IRoomItem<TSelf, TLogic, TContext>
    where TSelf : IRoomItem<TSelf, TLogic, TContext>
    where TContext : IRoomItemContext<TSelf, TLogic, TContext>
    where TLogic : IFurnitureLogic<TSelf, TLogic, TContext>
{
    public required PlayerId OwnerId { get; set; }
    public required string OwnerName { get; set; } = string.Empty;
    public required FurnitureDefinitionSnapshot Definition { get; init; }

    public TLogic Logic { get; private set; } = default!;

    IFurnitureLogic IRoomItem.Logic => Logic;

    private IExtraData _extraData = null!;
    private RoomItemSnapshot? _snapshot;

    public Altitude Height => Z + GetStackHeight();
    public IExtraData ExtraData => _extraData;
    public bool IsInvisible => false;
    public bool IsTemporary => FurniIdBands.IsTemporary(ObjectId.Value);
    public bool IsBuildersClub => FurniIdBands.IsBuildersClub(ObjectId.Value);

    public FurnitureOwnershipType Ownership =>
        IsBuildersClub ? FurnitureOwnershipType.BuildersClub
        : IsTemporary ? FurnitureOwnershipType.Temporary
        : FurnitureOwnershipType.Normal;

    public void SetLogic(IRoomObjectLogic logic) => Logic = (TLogic)logic;

    public void SetExtraData(string? extraData)
    {
        _extraData = new ExtraData(extraData);

        _extraData.SetAction(MarkDirty);
    }

    public void SetOwnerId(PlayerId ownerId)
    {
        if (ownerId == PlayerId.Invalid)
            return;

        OwnerId = ownerId;

        MarkDirty();
    }

    public void SetOwnerName(string ownerName)
    {
        OwnerName = ownerName;
    }

    public Altitude GetStackHeight() => Logic?.GetStackHeight() ?? Definition.StackHeight;

    public RoomItemSnapshot GetSnapshot()
    {
        // Room-active stuff data changes do not dirty persistent item data. They still
        // invalidate the wire snapshot used when another player enters the room.
        if (
            _dirty
            || _snapshot is null
            || !ReferenceEquals(_snapshot.StuffData, Logic.StuffData.GetSnapshot())
        )
        {
            _snapshot = BuildSnapshot();
            _dirty = false;
        }

        return _snapshot;
    }

    protected abstract RoomItemSnapshot BuildSnapshot();

    public abstract IComposer GetAddComposer();

    public abstract IComposer GetUpdateComposer();

    public abstract IComposer GetRefreshStuffDataComposer();

    public abstract IComposer GetRemoveComposer(
        PlayerId pickerId,
        bool isExpired = false,
        int delay = 0
    );

    public abstract IComposer GetHideComposer();
}
