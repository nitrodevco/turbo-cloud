using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Quests;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events.RoomItem;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic.Furniture;

namespace Turbo.Rooms.Object.Logic.Furniture;

public abstract class FurnitureLogic<TObject, TSelf, TContext>
    : RoomObjectLogic<TObject, TSelf, TContext>,
        IFurnitureLogic<TObject, TSelf, TContext>
    where TObject : IRoomItem<TObject, TSelf, TContext>
    where TContext : IRoomItemContext<TObject, TSelf, TContext>
    where TSelf : IFurnitureLogic<TObject, TSelf, TContext>
{
    protected readonly IStuffDataFactory _stuffDataFactory;

    protected virtual StuffPersistanceType _stuffPersistanceType => StuffPersistanceType.Persistent;
    protected virtual StuffDataType _stuffDataType => StuffDataType.LegacyKey;

    /// <summary>
    /// Whether an item that never stored any data sends empty data rather than state "0": a
    /// stateless one does (hhus, 2026-10-12: floors, modules, chairs), and so does a logic whose
    /// data is not a state at all.
    /// </summary>
    protected virtual bool _emptyUntilStored => _ctx.Definition.TotalStates == 0;

    public IStuffData StuffData { get; private set; }

    IRoomItemContext IFurnitureLogic.Context => Context;

    public FurnitureLogic(IStuffDataFactory stuffDataFactory, TContext ctx)
        : base(ctx)
    {
        _stuffDataFactory = stuffDataFactory;

        StuffData = _emptyUntilStored
            ? _stuffDataFactory.CreateStuffDataFromExtraData(
                _stuffDataType,
                ctx.RoomObject.ExtraData,
                string.Empty
            )
            : _stuffDataFactory.CreateStuffDataFromExtraData(
                _stuffDataType,
                ctx.RoomObject.ExtraData
            );
    }

    public virtual FurnitureUsageType GetUsagePolicy() =>
        _ctx.Definition.TotalStates == 0 ? FurnitureUsageType.Nobody : _ctx.Definition.UsagePolicy;

    /// <summary>
    /// Who may use the item. By default that is its usage policy, which is also what the client
    /// is told. A logic whose use belongs to one person (a seed, a pet package) overrides this
    /// and keeps its policy at Nobody, so nobody else is offered a use at all. Never give such an
    /// item a wider policy just so its use gets through: that is what the client draws.
    /// </summary>
    public virtual Task<bool> CanUseAsync(ActionContext ctx) =>
        SecurityModule.CanUseFurniAsync(ctx, GetUsagePolicy());

    public virtual bool CanToggle() => false;

    // Per logic type: whether it brings a use of its own rather than the plain state step.
    private static readonly ConcurrentDictionary<Type, bool> _ownUse = new();

    /// <summary>
    /// Whether a player's use of the item does anything. The plain use only steps the item to
    /// its next state, so an item without states has none: Habbo answers a use of a stateless
    /// chair with nothing at all and "Furni Is Used" does not fire (official client capture
    /// 2026-10-24, 3 of 3; a lamp in the same box fired it). A logic with a use of its own
    /// (an <see cref="OnUseAsync"/> override) is always usable.
    /// </summary>
    public virtual bool HasUse() =>
        _ctx.RoomObject.Definition.TotalStates > 1
        || _ownUse.GetOrAdd(GetType(), type =>
            type.GetMethod(
                nameof(OnUseAsync),
                [typeof(ActionContext), typeof(int), typeof(CancellationToken)]
            )?.DeclaringType
                is not { IsGenericType: true } declaring
            || declaring.GetGenericTypeDefinition() != typeof(FurnitureLogic<,,>)
        );

    public virtual bool CanChangeState() => true;

    public virtual bool CanWiredToggle() => true;

    public virtual bool ReportsOwnUse() => false;

    public virtual bool CanRoll() => false;

    public virtual Altitude GetStackHeight() => 0;

    public virtual int GetState() => StuffData.GetState();

    public virtual string GetLegacyString() => StuffData.GetLegacyString();

    public virtual int GetNextToggleableState()
    {
        var totalStates = _ctx.RoomObject.Definition.TotalStates;

        return totalStates == 0 ? 0 : (StuffData.GetState() + 1) % totalStates;
    }

    public virtual int GetPrevToggleableState()
    {
        var totalStates = _ctx.RoomObject.Definition.TotalStates;

        return totalStates == 0 ? 0 : (StuffData.GetState() - 1 + totalStates) % totalStates;
    }

    public virtual async Task SetStateAsync(int state, bool refresh = true)
    {
        StuffData.SetState(state.ToString());

        PersistStuffData(refresh);

        await OnStateChangedAsync(CancellationToken.None);
    }

    public virtual async Task SetLegacyDataAsync(string data, bool refresh = true)
    {
        StuffData.SetState(data);

        PersistStuffData(refresh);

        await OnStateChangedAsync(CancellationToken.None);
    }

    public virtual async Task<bool> SetMapDataAsync(
        IReadOnlyDictionary<string, string> entries,
        bool refresh = true
    )
    {
        if (StuffData is not IMapStuffData mapData)
            return false;

        foreach (var (key, value) in entries)
            mapData.Data[key] = value;

        mapData.MarkDirty();

        PersistStuffData(refresh);

        await OnStateChangedAsync(CancellationToken.None);

        return true;
    }

    public virtual void ApplyCatalogParam(string extraParam) { }

    public virtual Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    ) => Task.FromResult(false);

    /// <summary>Whether the acting player may edit furniture here (room rights).</summary>
    protected Task<bool> HasRightsAsync(ActionContext ctx) =>
        SecurityModule.CanManipulateFurniAsync(ctx);

    /// <summary>
    /// Counts a reward track action (<see cref="RewardTrackActionTypes"/>) of the player behind
    /// <paramref name="avatar"/>; a bot or a pet counts nothing.
    /// </summary>
    protected void CountRewardTrackAction(IRoomAvatar avatar, string actionType)
    {
        if (avatar is IRoomPlayer player)
            CountRewardTrackAction(player.PlayerId, actionType);
    }

    /// <inheritdoc cref="CountRewardTrackAction(IRoomAvatar, string)"/>
    protected void CountRewardTrackAction(PlayerId playerId, string actionType) =>
        GrainFactory.CountRewardTrackAction(playerId, actionType, Logger);

    /// <summary>
    /// Whether the acting player owns this item itself. The room's owner may not turn a guest's
    /// furni into something of theirs; for that, see <see cref="IsOwnedOutrightBy"/>.
    /// </summary>
    protected bool IsItemOwner(ActionContext ctx) => _ctx.RoomObject.OwnerId == ctx.PlayerId;

    /// <summary>
    /// Whether the acting player owns this item and it is theirs for good: neither lent by the
    /// Builders Club nor temporary (placed by wired, owned by the wired box's owner). The rule
    /// for turning the item into something else that is theirs to keep (credits, a present's
    /// contents, a pet, clothing, an effect, a prize): a borrowed or temporary furni is worth nothing, so
    /// it never becomes anything that is.
    /// </summary>
    protected bool IsOwnedOutrightBy(ActionContext ctx) =>
        IsItemOwner(ctx) && !IsBorrowedOrTemporary;

    /// <summary>Whether the Builders Club lends this item or wired placed it for the time being.</summary>
    protected bool IsBorrowedOrTemporary =>
        _ctx.RoomObject.IsTemporary || _ctx.RoomObject.IsBuildersClub;

    /// <summary>
    /// Whether the acting player owns this item or the room. The rule for changing how an item
    /// stands in the room (engraving a trophy), which the room's owner
    /// may do too. Two meanings of "owner", named apart, so a new logic picks one on purpose.
    /// </summary>
    protected async Task<bool> IsItemOrRoomOwnerAsync(ActionContext ctx) =>
        IsItemOwner(ctx) || await SecurityModule.GetIsRoomOwnerAsync(ctx);

    /// <summary>Logs a refused interaction with the ids that identify it, and yields false.</summary>
    protected bool Reject(ActionContext ctx, FurnitureInteraction interaction, string reason)
    {
        Logger.LogWarning(
            "Rejected {Interaction} on item {ItemId} in room {RoomId} by player {PlayerId}: {Reason}",
            interaction.GetType().Name,
            _ctx.ObjectId,
            _ctx.RoomId,
            ctx.PlayerId,
            reason
        );

        return false;
    }

    /// <summary>Replaces int-array stuff data wholesale. False when this item's data is not numeric.</summary>
    protected async Task<bool> SetNumberDataAsync(IReadOnlyList<int> values, bool refresh = true)
    {
        if (StuffData is not INumberStuffData numbers)
            return false;

        numbers.Data.Clear();
        numbers.Data.AddRange(values);
        numbers.MarkDirty();

        PersistStuffData(refresh);

        await OnStateChangedAsync(CancellationToken.None);

        return true;
    }

    /// <summary>Replaces string-array stuff data wholesale. False when this item's data is not a string array.</summary>
    protected async Task<bool> SetStringDataAsync(IReadOnlyList<string> values, bool refresh = true)
    {
        if (StuffData is not IStringStuffData strings)
            return false;

        strings.Data.Clear();
        strings.Data.AddRange(values);
        strings.MarkDirty();

        PersistStuffData(refresh);

        await OnStateChangedAsync(CancellationToken.None);

        return true;
    }

    /// <summary>Writes the current stuff data into the item's extra data and, optionally, to the room.</summary>
    protected void PersistStuffData(bool refresh)
    {
        if (_stuffPersistanceType == StuffPersistanceType.Persistent)
            _ctx.RoomObject.ExtraData.UpdateSection(
                ExtraDataSectionType.STUFF,
                JsonSerializer.SerializeToNode(StuffData, StuffData.GetType())
            );

        if (refresh)
            _ctx.RefreshStuffDataAsync()
                .LogAndForget(Logger, "refresh furni data in room {RoomId}", _roomGrain.RoomId);
    }

    /// <summary>
    /// Stores <paramref name="settled"/> in place of a state only a timer ends
    /// (<paramref name="passing"/>: a dice rolling, a toy played with), telling no one. For an item
    /// that loads, whose timer went with the room that unloaded, and for one picked up, whose timer
    /// is cancelled: either kept the state for good.
    /// </summary>
    protected void EndPassingState(string passing, string settled)
    {
        if (StuffData.GetLegacyString() == passing)
            StoreState(settled);
    }

    /// <summary>
    /// Stores a state telling no one, neither the room nor wired: for an item being placed, loaded
    /// or picked up, which the room is shown, or loses, as it is then.
    /// </summary>
    protected void StoreState(string state)
    {
        StuffData.SetState(state);
        PersistStuffData(false);
    }

    public override Task OnAttachAsync(CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new RoomItemAttatchedEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ActionContext.System,
                ObjectId = _ctx.ObjectId,
            },
            ct
        );

    public override Task OnDetachAsync(CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new RoomItemDetachedEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ActionContext.System,
                ObjectId = _ctx.ObjectId,
            },
            ct
        );

    public virtual Task OnStateChangedAsync(CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new RoomItemStateChangedEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ActionContext.System,
                ObjectId = _ctx.ObjectId,
            },
            ct
        );

    public virtual Task OnMoveAsync(ActionContext ctx, int prevIdx, CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new RoomItemMovedEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ctx,
                ObjectId = _ctx.ObjectId,
                PrevIdx = prevIdx,
                TileChanged =
                    prevIdx < 0
                    || _ctx is not IRoomFloorItemContext floorCtx
                    || floorCtx.GetTileIdx() != prevIdx,
            },
            ct
        );

    public virtual Task OnPlaceAsync(ActionContext ctx, CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new RoomItemPlacedEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ctx,
                ObjectId = _ctx.ObjectId,
                IsBuildersClub = _ctx.RoomObject.IsBuildersClub,
            },
            ct
        );

    public virtual FurniturePickupConfirmation? GetPickupConfirmation() => null;

    public virtual Task OnPickupAsync(ActionContext ctx, CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new RoomItemPickupEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ctx,
                ObjectId = _ctx.ObjectId,
            },
            ct
        );

    public virtual Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        SetStateAsync(GetNextToggleableState());

    public virtual Task OnClickAsync(ActionContext ctx, int param, CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new RoomItemClickedEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ctx,
                ObjectId = _ctx.ObjectId,
            },
            ct
        );
}
