using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Snapshots.Furniture;

namespace Turbo.Primitives.Rooms.Grains;

public partial interface IRoomGrain
{
    public Task<bool> AddItemAsync(IRoomItem item, CancellationToken ct);

    /// <summary>
    /// Picks an item up for the player. An item that loses something on the way out
    /// (<c>IFurnitureLogic.GetPickupConfirmation</c>) is not picked up unless
    /// <paramref name="confirmed"/>: the player is asked instead, and their answer is this call
    /// again with it set.
    /// </summary>
    public Task<bool> RemoveItemByIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        bool confirmed,
        CancellationToken ct
    );

    /// <summary>
    /// Hands <paramref name="message"/> to the plugin furni logic of floor item
    /// <paramref name="itemId"/> (its <c>FurniLogic.OnMessageAsync</c>), in the room's turn: one way
    /// for a plugin's packet handler, command or task to reach its own furni. Never throws for the
    /// caller: an item not in the room is <see cref="FurniLogicReplyStatus.UnknownItem"/>, one not
    /// running the logic <see cref="FurniLogicMessage.Key"/> names is
    /// <see cref="FurniLogicReplyStatus.WrongLogic"/>, and a logic that throws is
    /// <see cref="FurniLogicReplyStatus.Failed"/>. Loads the room's furni when it is not loaded.
    /// </summary>
    public Task<FurniLogicReply> InvokeFurniLogicAsync(
        int itemId,
        FurniLogicMessage message,
        CancellationToken ct
    );

    /// <summary>
    /// Staff taking an item out of the room from the admin panel: back to its owner's inventory,
    /// as a moderator picking it up would send it. False when it does not stand in the room or
    /// the room would not let it go (a borrowed or a temporary item goes as it always does).
    /// </summary>
    public Task<bool> StaffPickupItemAsync(int itemId, int staffPlayerId, CancellationToken ct);

    public Task<bool> UseItemByIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        int param,
        CancellationToken ct
    );
    public Task<bool> ClickItemByIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        int param,
        CancellationToken ct
    );

    /// <summary>
    /// A dedicated furniture action such as throwing a dice. False when the item does not
    /// respond to it, the caller may not use the item, or the request is invalid right now.
    /// </summary>
    public Task<bool> InteractWithItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        FurnitureInteraction interaction,
        CancellationToken ct
    );

    /// <summary>
    /// A furniture action another grain sends to an item of a room it is not in (a teleporter
    /// letting go of the half in another room it was paired with). Nobody has to be in the room:
    /// its contents are loaded when they are not, and the action runs as the hotel's
    /// (<see cref="ActionContext.CreateForSystem"/>), so the item's logic can tell it from a
    /// player's. False, and nothing logged as a failure, when the item no longer stands here.
    /// A room tells another room this and never awaits it.
    /// </summary>
    public Task<bool> InteractWithItemRemotelyAsync(
        RoomObjectId itemId,
        FurnitureInteraction interaction,
        CancellationToken ct
    );

    /// <summary>
    /// A music action (the jukebox playlist, what is playing, adding or taking out a disk). The
    /// client plays one jukebox and one sound machine per room and names no item, so it goes to
    /// the room's jukebox, or to its sound machine. False when the room has none or it refused.
    /// </summary>
    public Task<bool> InteractWithMusicPlayerAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    );

    /// <summary>Sets a post-it's colour and text. Rights or ownership of the note required.</summary>
    public Task<bool> SetItemDataAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        string color,
        string text,
        CancellationToken ct
    );

    /// <summary>Merges key/value entries into an item's map data. Rights required.</summary>
    public Task<bool> SetObjectDataAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        IReadOnlyDictionary<string, string> entries,
        CancellationToken ct
    );

    /// <summary>The item's legacy data string, or null when it does not exist.</summary>
    public Task<string?> GetItemDataAsync(RoomObjectId itemId, CancellationToken ct);

    /// <summary>
    /// Destroys an item: it leaves the room and is deleted rather than returned to anyone's
    /// inventory. Rights or ownership required.
    /// </summary>
    public Task<bool> DeleteItemByIdAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    );

    /// <summary>
    /// A player destroying a wall item (a post-it or photo) from its widget: only the room's
    /// owner or a player controlling every room may, and nothing returns to an inventory.
    /// </summary>
    public Task<bool> RemoveWallItemAsync(
        ActionContext ctx,
        RoomObjectId itemId,
        CancellationToken ct
    );

    /// <summary>
    /// How many items this player has standing in this room. Counted from the live room rather
    /// than from the furniture rows, because an item placed a moment ago has not been flushed
    /// yet and the player is about to be told how much they stand to get back.
    /// </summary>
    public Task<int> GetItemCountByOwnerAsync(PlayerId ownerId, CancellationToken ct);

    /// <summary>
    /// Everything <paramref name="ownerId"/> owns standing in this room goes back to their
    /// inventory, as <c>:pickall</c> sends it, for a player who need not be in the room (the
    /// inventory's By Room tab, client build 116); borrowed and temporary furni stay. The room's
    /// furni are loaded when they are not. False, logged, when that failed.
    /// </summary>
    public Task<bool> PickUpAllOwnedFromAfarAsync(PlayerId ownerId, CancellationToken ct);

    public Task<RoomItemSnapshot?> GetItemSnapshotByIdAsync(
        RoomObjectId itemId,
        CancellationToken ct
    );
}
