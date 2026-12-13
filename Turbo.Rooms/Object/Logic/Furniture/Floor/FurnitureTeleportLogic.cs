using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Quests;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A teleporter, one half of a linked pair (<see cref="RoomLinkerData.ItemId"/> names the
/// other half; the room it stands in is looked up when it is used). It walks a player in as
/// every <see cref="FurnitureTransportLogic"/> does; once they are inside it shuts, then flashes
/// (<see cref="TeleportStates.ACTIVE"/>) and hands them over: to the other half in this room,
/// which flashes, opens and lets them walk out; or, for a half in another room, forwards them
/// there, where they arrive inside it (<see cref="IRoomArrivalLogic"/>) past the door but not
/// past bans or capacity. With no usable other half (never paired, in an inventory, busy), it
/// opens again and lets them back out.
/// </summary>
[RoomObjectLogic(TeleportFurniture.LOGIC_NAME)]
public class FurnitureTeleportLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureTransportLogic(stuffDataFactory, ctx)
{
    // The half in another room it must let go of once it holds nobody (0 for none): that half
    // was paired anew while this one had someone inside.
    private int _letGoOfWhenFree;

    public override Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    ) =>
        interaction switch
        {
            RelinkTeleportInteraction relink => RelinkAsync(ctx, relink, ct),
            ReleaseTeleportLinkInteraction release => Task.FromResult(LetGoOf(ctx, release)),
            _ => base.OnInteractAsync(ctx, interaction, ct),
        };

    /// <summary>
    /// The owner pairs this teleporter with another of theirs standing in this room (the info
    /// stand's relink dialog, build 116 on): each becomes the other's partner. A half either of
    /// them was paired with before is released when it still names it back, whoever owns it,
    /// so that it leads nowhere rather than to a teleporter that no longer leads back. One
    /// standing in this room is this room's to change. One in another room or in an inventory
    /// is its room's or its owner's inventory's: they are told, not awaited, and release it
    /// themselves (<see cref="ReleaseTeleportLinkInteraction"/>,
    /// <c>IInventoryGrain.ReleaseTeleportLinkAsync</c>). Refused while either of the two, or a
    /// half to release in this room, holds someone, rather than break their trip; and while a
    /// half to release is kept inside another furni (a wired chest, a present), which nothing
    /// can release.
    /// </summary>
    private async Task<bool> RelinkAsync(
        ActionContext ctx,
        RelinkTeleportInteraction relink,
        CancellationToken ct
    )
    {
        if (!IsRelinkableBy(ctx))
            return Reject(ctx, relink, "not a teleporter the player owns outright");

        if (relink.TargetItemId == _ctx.ObjectId)
            return Reject(ctx, relink, "a teleporter cannot be paired with itself");

        if (
            !TryGetOtherHalfHere(relink.TargetItemId, out var target) || !target.IsRelinkableBy(ctx)
        )
            return Reject(
                ctx,
                relink,
                $"item {relink.TargetItemId} is not a teleporter of the player's standing here"
            );

        if (IsBusy || target.IsBusy)
            return Reject(ctx, relink, "one of the two is in use");

        var (release, refusal) = await FindPartnerToReleaseAsync(target, ct);
        var (targetRelease, targetRefusal) = await target.FindPartnerToReleaseAsync(this, ct);

        if ((refusal ?? targetRefusal) is { } reason)
            return Reject(ctx, relink, reason);

        release?.Invoke();
        targetRelease?.Invoke();

        LinkTo(target._ctx.ObjectId.Value);
        target.LinkTo(_ctx.ObjectId.Value);

        return true;
    }

    /// <summary>
    /// Whether the acting player may pair this half anew: a teleporter proper (a room linker is
    /// not offered by the client's dialog), theirs, and neither lent nor temporary.
    /// </summary>
    private bool IsRelinkableBy(ActionContext ctx) =>
        TeleportFurniture.IsTeleport(_ctx.Definition.LogicName) && IsOwnedOutrightBy(ctx);

    /// <summary>
    /// How the half that is left behind when this one is paired with
    /// <paramref name="newPartner"/> is released: the one it leads to now. Standing in this
    /// room and still leading back, its link is cleared here. In another room or an inventory,
    /// that room or inventory is told to; whether it still leads back is theirs to check, as
    /// only they know its data as it stands. Nothing to do when this half leads nowhere, to the
    /// new partner already, to a half in this room that has since been pointed elsewhere, or to
    /// an item that no longer exists. A reason instead when the relink cannot go ahead: that
    /// half holds someone in this room, or is kept where nothing can release it.
    /// </summary>
    private async Task<(Action? Release, string? Refusal)> FindPartnerToReleaseAsync(
        FurnitureTeleportLogic newPartner,
        CancellationToken ct
    )
    {
        var partnerId = PartnerItemId;

        if (partnerId <= 0 || partnerId == newPartner._ctx.ObjectId.Value)
            return (null, null);

        if (FurniModule.TryGetFloorItem(partnerId, out var partnerItem))
        {
            if (
                partnerItem.Logic is not FurnitureTeleportLogic partner
                || partner.PartnerItemId != _ctx.ObjectId.Value
            )
                return (null, null);

            return partner.IsBusy
                ? (null, $"its previous partner {partnerId} is in use")
                : (() => partner.LinkTo(0), null);
        }

        if (await FurniModule.FindOutsideRoomAsync(partnerId, ct) is not { } whereabouts)
            return (null, null);

        // Inside a wired chest or a present it is in no room and no inventory, and its row is
        // nobody's to rewrite; and a row that says this room for an item this room does not
        // have is not one to act on.
        if (whereabouts.IsHeld || whereabouts.RoomId == _roomGrain.RoomId)
            return (null, $"its previous partner {partnerId} is kept where it cannot be released");

        return whereabouts.RoomId is { } farRoomId
            ? (() => TellRoomToRelease(farRoomId, partnerId), null)
            : (() => TellInventoryToRelease(whereabouts.OwnerId, partnerId), null);
    }

    /// <summary>
    /// Has the room a former partner stands in release it. Told, not awaited: a room never waits
    /// on another room, and that room may have to load first.
    /// </summary>
    private void TellRoomToRelease(RoomId farRoomId, int partnerId) =>
        GrainFactory
            .GetRoomGrain(farRoomId)
            .InteractWithItemRemotelyAsync(
                partnerId,
                new ReleaseTeleportLinkInteraction { FormerPartnerId = _ctx.ObjectId },
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "release teleporter {ItemId} in room {RoomId} from {FormerPartnerId}",
                partnerId,
                farRoomId,
                _ctx.ObjectId
            );

    /// <summary>
    /// Has the inventory a former partner lies in release it, whoever's it is. Told, not
    /// awaited, as the room is: that inventory may have thousands of furni to load first.
    /// </summary>
    private void TellInventoryToRelease(PlayerId ownerId, int partnerId) =>
        GrainFactory
            .GetInventoryGrain(ownerId)
            .ReleaseTeleportLinkAsync(partnerId, _ctx.ObjectId, CancellationToken.None)
            .LogAndForget(
                Logger,
                "release teleporter {ItemId} in the inventory of player {PlayerId} from {FormerPartnerId}",
                partnerId,
                ownerId,
                _ctx.ObjectId
            );

    /// <summary>
    /// The half this one leads to was paired with another, in another room: this one lets go.
    /// Only the hotel asks (<c>IRoomGrain.InteractWithItemRemotelyAsync</c>); a half pointed
    /// elsewhere since is left as it is. While it holds someone it waits until they are out:
    /// their trip goes on as it began, and it lets go when it lets them go.
    /// </summary>
    private bool LetGoOf(ActionContext ctx, ReleaseTeleportLinkInteraction release)
    {
        if (ctx.Origin != ActionOrigin.System)
            return Reject(ctx, release, "only the room of the half paired anew may ask");

        var formerPartnerId = release.FormerPartnerId.Value;

        if (formerPartnerId <= 0 || PartnerItemId != formerPartnerId)
            return false;

        if (IsBusy)
            _letGoOfWhenFree = formerPartnerId;
        else
            LinkTo(0);

        return true;
    }

    /// <summary>
    /// Takes a player handed over by the other half in this room. False when it is busy, and
    /// the sender lets them back out instead.
    /// </summary>
    private bool TryReserve(IRoomAvatar avatar)
    {
        if (IsBusy)
            return false;

        Hold(avatar);

        return true;
    }

    // Inside: it shuts, and a step later sends them.
    protected override async Task OnInsideAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await ShowAsync(TeleportStates.CLOSED);

        Schedule(StepMs, SendAsync);
    }

    private async Task SendAsync(CancellationToken ct)
    {
        if (!TryGetOccupant(out var avatar) || !IsInside(avatar))
        {
            await CloseAndReleaseAsync();

            return;
        }

        await ShowAsync(TeleportStates.ACTIVE);

        var partnerId = PartnerItemId;
        var partnerRoomId =
            partnerId > 0 ? await FurniModule.GetRoomIdOfItemAsync(partnerId, ct) : null;

        if (partnerRoomId == _roomGrain.RoomId)
        {
            if (
                FurniModule.TryGetFloorItem(partnerId, out var partnerItem)
                && partnerItem.Logic is FurnitureTeleportLogic partner
                && partner.TryReserve(avatar)
            )
            {
                CountRewardTrackAction(avatar, RewardTrackActionTypes.TELEPORT);
                Schedule(StepMs, token => HandOverAsync(partner, token));

                return;
            }
        }
        else if (partnerRoomId is { } otherRoomId && avatar is IRoomPlayer player)
        {
            CountRewardTrackAction(avatar, RewardTrackActionTypes.TELEPORT);
            Schedule(StepMs, token =>
                ForwardAsync(
                    player,
                    otherRoomId,
                    // They arrive through the other half, which also lets them past that
                    // room's door.
                    new RoomEntrySnapshot
                    {
                        Method = RoomEntryMethodType.Teleport,
                        TeleportId = partnerId,
                        SourceRoomId = _roomGrain.RoomId,
                    },
                    token
                )
            );

            return;
        }

        // Nowhere to go: it opens again and lets them back out.
        Schedule(StepMs, OpenToLetOutAsync);
    }

    private async Task HandOverAsync(FurnitureTeleportLogic partner, CancellationToken ct)
    {
        if (!TryGetOccupant(out var avatar) || !IsInside(avatar))
        {
            partner.Release();
            await CloseAndReleaseAsync();

            return;
        }

        await AvatarModule.RelocateAvatarAsync(avatar, partner._ctx.GetTileIdx(), ct);

        avatar.SetRotation(partner._ctx.RoomObject.Rotation);
        avatar.MarkDirty();

        // The player is the other half's now; this one shuts behind them.
        Free();

        await ShowAsync(TeleportStates.CLOSED);
        await partner.ReceiveArrivalAsync(avatar, ct);
    }

    /// <summary>
    /// Lets go of the half it was asked to while it held someone, unless that half was pointed
    /// elsewhere meanwhile.
    /// </summary>
    protected override void OnFreed()
    {
        if (_letGoOfWhenFree == 0)
            return;

        if (PartnerItemId == _letGoOfWhenFree)
            LinkTo(0);

        _letGoOfWhenFree = 0;
    }

    /// <summary>The item this half leads to (<c>~teleport.target_id</c>); 0 when it leads nowhere.</summary>
    public int PartnerItemId =>
        FurnitureExtraDataSections
            .Read<RoomLinkerData>(
                _ctx.RoomObject.ExtraData,
                _ctx.Definition.ExtraData,
                RoomLinkerData.SECTION,
                Logger
            )
            ?.ItemId
        ?? 0;

    /// <summary>
    /// The item another half may be: one of this half's kind (a teleporter for a teleporter, a
    /// room linker for a room linker) standing in this room, and not this half itself. What the
    /// relink dialog offers, and all <c>~teleport.target_id</c> may name: an id from anywhere
    /// else would lead its users past the door of whatever room that item stands in.
    /// </summary>
    private bool TryGetOtherHalfHere(
        int itemId,
        [NotNullWhen(true)] out FurnitureTeleportLogic? other
    )
    {
        other =
            itemId != _ctx.ObjectId.Value
            && FurniModule.TryGetFloorItem(itemId, out var item)
            && item.Logic is FurnitureTeleportLogic logic
            && logic.GetType() == GetType()
                ? logic
                : null;

        return other is not null;
    }

    /// <summary>
    /// Points this half at another of its kind standing in this room - what writing
    /// <c>~teleport.target_id</c> does (to another linker of the room, as the Wired Faculty
    /// describes it). Only this half changes. False, and nothing changes, for any other id.
    /// </summary>
    public bool TryLinkToHalfHere(int itemId)
    {
        if (!TryGetOtherHalfHere(itemId, out _))
            return false;

        LinkTo(itemId);

        return true;
    }

    /// <summary>Stores the item this half leads to; 0 for none. The caller has checked it.</summary>
    public void LinkTo(int itemId) =>
        _ctx.RoomObject.ExtraData.UpdateSection(
            RoomLinkerData.SECTION,
            new RoomLinkerData { ItemId = itemId }
        );
}
