using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Events.RoomObject;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Furniture.Wall;

namespace Turbo.Rooms.Grains.Modules;

public sealed partial class RoomObjectModule(RoomGrain roomGrain) : RoomGrainComponent(roomGrain)
{
    public async Task<bool> AttatchObjectAsync(IRoomObject roomObject, CancellationToken ct)
    {
        switch (roomObject)
        {
            case IRoomItem item:
                return await AttachItemAsync(item, ct);
            case IRoomAvatar avatar:
                await AttachAvatarAsync(avatar, ct);

                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Takes an avatar into the room, onto the tile it was made to step to. As a furni, it is in
    /// all the way or not at all (<see cref="UndoAttachAsync(IRoomAvatar)"/>).
    /// </summary>
    private async Task AttachAvatarAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        if (!State.AvatarsByObjectId.TryAdd(avatar.ObjectId, avatar))
            throw new TurboException(TurboErrorCodeEnum.AvatarNotFound);

        if (avatar is IRoomPet pet)
            State.Pets.Add(pet);
        else if (avatar is IRoomBot bot)
            State.Bots.Add(bot);

        var attached = false;

        try
        {
            await _roomGrain.PublishRoomEventAsync(
                new RoomObjectAttatchedEvent
                {
                    RoomId = State.RoomId,
                    CausedBy = ActionContext.CreateForSystem(State.RoomId),
                    ObjectId = avatar.ObjectId,
                },
                ct
            );

            await AvatarModule.ProcessNextAvatarStepAsync(avatar, ct);

            var users = new UsersMessageComposer { Avatars = [avatar.GetSnapshot()] };

            attached = true;

            // A player walking in is sent their own avatar first thing in the rest of their
            // entry (RoomGrain.BuildEntryTailAsync); through the room it would reach them
            // whenever the stream does, after the entry rather than at its head.
            if (avatar is IRoomPlayer player)
                _roomGrain
                    .SendComposerToRoomExceptAsync(users, [player.PlayerId], CancellationToken.None)
                    .LogAndForget(Logger, "send a new avatar to room {RoomId}", State.RoomId);
            else
                _roomGrain.SendComposerToRoomAndForget(users);
        }
        finally
        {
            if (!attached)
                await UndoAttachAsync(avatar);
        }
    }

    /// <summary>
    /// Takes out an avatar that did not get all the way in. Who was told that it came is told that
    /// it went; the room's users never heard of it.
    /// </summary>
    private async Task UndoAttachAsync(IRoomAvatar avatar)
    {
        try
        {
            await PublishDetachedAsync(avatar, CancellationToken.None);
        }
        finally
        {
            LetGoOf(avatar);
            MapModule.RemoveAvatar(avatar, false);
        }
    }

    private Task PublishDetachedAsync(IRoomAvatar avatar, CancellationToken ct) =>
        _roomGrain.PublishRoomEventAsync(
            new RoomObjectDetatchedEvent
            {
                RoomId = State.RoomId,
                CausedBy = ActionContext.CreateForSystem(State.RoomId),
                ObjectId = avatar.ObjectId,
            },
            ct
        );

    private void LetGoOf(IRoomAvatar avatar)
    {
        State.AvatarsByObjectId.Remove(avatar.ObjectId);

        if (avatar is IRoomPet pet)
            State.Pets.Remove(pet);
        else if (avatar is IRoomBot bot)
            State.Bots.Remove(bot);
    }

    /// <summary>
    /// Takes a furni into the room, all the way or not at all: one that fails on the way in is
    /// taken out again (<see cref="UndoAttachAsync(IRoomItem)"/>), and the failure is the caller's.
    /// </summary>
    private async Task<bool> AttachItemAsync(IRoomItem item, CancellationToken ct)
    {
        if (State.ItemsById.ContainsKey(item.ObjectId))
            throw new TurboException(TurboErrorCodeEnum.FloorItemNotFound);

        if (!State.OwnerNamesById.TryGetValue(item.OwnerId, out string? value))
        {
            var ownerName = await _roomGrain
                ._grainFactory.GetPlayerDirectoryGrain()
                .GetPlayerNameAsync(item.OwnerId, ct);

            value = ownerName;
            State.OwnerNamesById[item.OwnerId] = value;
        }

        item.SetOwnerName(value ?? string.Empty);

        var attached = false;

        try
        {
            // A temporary furni has no row to write, so its changes are not queued.
            if (!item.IsTemporary)
                item.SetAction(objectId => State.DirtyItemIds.Add(objectId));

            // Its logic before it is in the room: the room finds a furni by what its logic is.
            if (!EnsureLogic(item))
                return false;

            State.ItemsById.Add(item);

            await item.Logic.OnAttachAsync(ct);

            attached = MapModule.AddItem(item);

            return attached;
        }
        finally
        {
            if (!attached)
                await UndoAttachAsync(item);
        }
    }

    /// <summary>
    /// Takes out a furni that did not get all the way in. Whoever its logic told that it came is
    /// told that it went, while it is still in the room as any furni that leaves is. It was not
    /// picked up, so what is stored for it stays.
    /// </summary>
    private async Task UndoAttachAsync(IRoomItem item)
    {
        if (State.ItemsById.ContainsKey(item.ObjectId))
        {
            try
            {
                await item.Logic.OnDetachAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(
                    ex,
                    "Item {ItemId}, which could not be attached to room {RoomId}, failed to detach",
                    item.ObjectId,
                    State.RoomId
                );
            }

            State.ItemsById.Remove(item.ObjectId);
        }

        TimerSystem.Cancel(item.ObjectId);
        item.SetAction(null);
        State.DirtyItemIds.Remove(item.ObjectId);
    }

    /// <param name="reportBorrow">
    /// False when the caller is letting go of many at once and will report the borrows it gave
    /// back itself, so the borrower hears one new total rather than one per furni.
    /// </param>
    /// <param name="removeDelayMs">How long the client waits before it takes the item away.</param>
    /// <param name="toldFirst">
    /// A player in the room who is sent something of their own straight after (the picked-up
    /// item in their inventory): they are told of the removal and the heights it changed
    /// directly, so what follows reaches them after it; through the room it would come later.
    /// </param>
    public async Task<bool> RemoveObjectAsync(
        ActionContext ctx,
        IRoomObject roomObject,
        CancellationToken ct,
        int pickerId = -1,
        bool announce = true,
        bool reportBorrow = true,
        int removeDelayMs = 0,
        PlayerId? toldFirst = null
    )
    {
        switch (roomObject)
        {
            case IRoomItem item:
            {
                if (!MapModule.RemoveItem(item))
                    return false;

                // A caller removing many items at once tells the room once for all of them.
                if (announce && toldFirst is { } playerId && playerId > 0)
                {
                    ImmutableArray<IComposer> composers =
                    [
                        item.GetRemoveComposer(pickerId, delay: removeDelayMs),
                        .. _roomGrain.TakeHeightMapUpdates(),
                    ];

                    await _roomGrain.SendComposersToRoomExceptAsync(composers, [playerId], ct);

                    foreach (var composer in composers)
                        await GrainFactory.SendComposerToPlayerAsync(playerId, composer, ct);
                }
                else if (announce)
                    await _roomGrain.SendComposerToRoomAsync(
                        item.GetRemoveComposer(pickerId, delay: removeDelayMs),
                        ct
                    );

                await item.Logic.OnDetachAsync(ct);
                await item.Logic.OnPickupAsync(ctx, ct);

                item.SetAction(null);

                State.ItemsById.Remove(item.ObjectId);

                // Nobody owns a borrowed furni, so leaving the room is the end of it, and the
                // borrow goes back to the club.
                if (item.IsBuildersClub && reportBorrow)
                    await _roomGrain
                        ._grainFactory.GetBuildersClubGrain()
                        .OnReturnedAsync(item.OwnerId, [item.Definition.LogicName], ct);

                // Where a furni goes is the caller's to write, with why: an inventory (a pickup,
                // ReturnItemsToOwnersAsync), back to the club (a borrowed one) or nowhere (a use
                // that deletes it).

                break;
            }
            case IRoomAvatar avatar:
            {
                await AvatarModule.StopWalkingAsync(avatar, ct);

                MapModule.RemoveAvatar(avatar, false);

                await PublishDetachedAsync(avatar, ct);

                await _roomGrain.SendComposerToRoomAsync(
                    new UserRemoveMessageComposer { ObjectId = avatar.ObjectId },
                    ct
                );

                LetGoOf(avatar);
                AvatarModule.RememberDeparted(avatar);

                break;
            }
        }

        return true;
    }

    // The logic provider's version the furni's logic was last checked against.
    private int _logicVersion = -1;

    /// <summary>
    /// After a logic type was registered or taken away (a plugin loading, reloading or
    /// unloading), gives each furni whose logic is no longer what its type makes
    /// (<see cref="IRoomObjectLogicProvider.IsCurrent"/>) a new one: the old one is detached (a
    /// failure, as from a reloaded plugin's disposed services, is logged), and the new one made
    /// and attached as the room's load does. One that fails is logged and the rest go on: a furni
    /// keeps its old logic until there is a new one, so none is ever without. A no-op until the
    /// provider's version moves.
    /// </summary>
    internal async Task RebindStaleLogicsAsync(CancellationToken ct)
    {
        var provider = _roomGrain._logicProvider;
        var version = provider.Version;

        if (version == _logicVersion)
            return;

        _logicVersion = version;

        State.ItemsById.ForgetLists();

        foreach (var item in State.ItemsById.Values.ToList())
        {
            if (provider.IsCurrent(item.Logic))
                continue;

            try
            {
                await item.Logic.OnDetachAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.LogWarning(
                    ex,
                    "The old logic of item {ItemId} in room {RoomId} failed to detach",
                    item.ObjectId,
                    State.RoomId
                );
            }

            try
            {
                if (CreateLogic(item) is not { } logic)
                    continue;

                State.ItemsById.SetLogic(item, logic);

                await logic.OnAttachAsync(ct);
            }
            catch (Exception ex)
                when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Logger.LogError(
                    ex,
                    "Item {ItemId} in room {RoomId} failed to take the logic {LogicType} as it is now",
                    item.ObjectId,
                    State.RoomId,
                    item.Definition.LogicName
                );
            }
        }
    }

    /// <summary>
    /// Gives a furni its logic without attaching it: nothing hears of it and the room does
    /// not change. Placement uses it so the spot check and the room's limits can tell what kind
    /// of furni a new item is (<see cref="RoomFurniModule.PlaceFloorItemAsync"/>) before anything
    /// is done that would have to be undone. Attaching later keeps the logic made here.
    /// </summary>
    internal bool EnsureLogic(IRoomItem item)
    {
        if (item.Logic is not null)
            return true;

        if (CreateLogic(item) is not { } logic)
            return false;

        item.SetLogic(logic);

        return true;
    }

    /// <summary>A new logic for a furni, of the type its definition names; null when it names none.</summary>
    private IRoomObjectLogic? CreateLogic(IRoomItem item)
    {
        var logicType = item.Definition.LogicName;
        IRoomObjectContext? ctx = item switch
        {
            IRoomFloorItem floor => new RoomFloorItemContext(_roomGrain, floor),
            IRoomWallItem wall => new RoomWallItemContext(_roomGrain, wall),
            _ => null,
        };

        return string.IsNullOrWhiteSpace(logicType) || ctx is null
            ? null
            : _roomGrain._logicProvider.CreateLogicInstance(logicType, ctx);
    }
}
