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
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A teleporter, one half of a linked pair (<see cref="RoomLinkerData.ItemId"/> names the
/// other half; the room it stands in is looked up when it is used). It runs the sequence the
/// client animates, one <c>RoomConfig.TeleportStepMs</c> step at a time:
/// <list type="number">
/// <item>Used from anywhere, it walks the player to the tile in front of it.</item>
/// <item>It opens (<see cref="TeleportStates.OPEN"/>), the player steps in, it shuts.</item>
/// <item>It flashes (<see cref="TeleportStates.ACTIVE"/>) and hands the player over: to the
/// other half in this room, which flashes, opens and lets them walk out; or, for a half in
/// another room, forwards them there, where they arrive inside it
/// (<see cref="IRoomArrivalLogic"/>) past the door but not past bans or capacity.</item>
/// <item>With no usable other half (never paired, in an inventory, busy), it opens again and
/// lets them back out.</item>
/// </list>
/// One player at a time; while it holds them their own walk requests are refused
/// (<see cref="IRoomAvatar.IsTeleporting"/>). Every step re-checks that the player is still
/// where it left them, and lets go the moment they are not.
/// </summary>
[RoomObjectLogic(TeleportFurniture.LOGIC_NAME)]
public class FurnitureTeleportLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx),
        IRoomArrivalLogic
{
    // Who is walking up to it and when it stops waiting for them; they are not held yet, so a
    // later click from someone else simply takes over.
    private RoomObjectId? _approachingId;
    private long _waitUntilMs;

    // Who it holds, from stepping in until they have walked out or left.
    private RoomObjectId? _occupantId;

    // The half in another room it must let go of once it holds nobody (0 for none): that half
    // was paired anew while this one had someone inside.
    private int _letGoOfWhenFree;

    private int StepMs => RoomConfig.TeleportStepMs;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    // Walkable only while it stands open for someone stepping in or out.
    public override bool CanWalk() => GetState() == TeleportStates.OPEN;

    public bool CanReceiveArrival => !IsBusy;

    private bool IsBusy => _occupantId is not null;

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        // Nobody is inside a teleporter that has just been placed or loaded.
        if (GetState() != TeleportStates.CLOSED)
            await SetStateAsync(TeleportStates.CLOSED, refresh: false);

        await base.OnAttachAsync(ct);
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);
        _approachingId = null;

        Release();

        await base.OnPickupAsync(ctx, ct);
    }

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (IsBusy || GetAvatar(ctx) is not { IsTeleporting: false } avatar)
            return;

        var map = MapModule;
        var tileIdx = _ctx.GetTileIdx();

        if (!TryGetFrontIdx(out var frontIdx))
            return;

        var avatarIdx = map.ToIdx(avatar.X, avatar.Y);

        if (avatarIdx == tileIdx)
            return;

        if (avatarIdx == frontIdx && !avatar.IsWalking)
        {
            await StepInAsync(avatar, ct);

            return;
        }

        var (frontX, frontY) = map.GetTileXY(frontIdx);

        if (!await AvatarModule.WalkAvatarToAsync(avatar, frontX, frontY, ct))
            return;

        _approachingId = avatar.ObjectId;
        _waitUntilMs = NowMs() + RoomConfig.TeleportWalkTimeoutMs;

        Schedule(RoomConfig.AvatarTickMs, WaitForApproachAsync);
    }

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
            !FurniModule.TryGetFloorItem(relink.TargetItemId, out var targetItem)
            || targetItem.Logic is not FurnitureTeleportLogic target
            || !target.IsRelinkableBy(ctx)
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
        var partnerId = GetPartnerId();

        if (partnerId <= 0 || partnerId == newPartner._ctx.ObjectId.Value)
            return (null, null);

        if (FurniModule.TryGetFloorItem(partnerId, out var partnerItem))
        {
            if (
                partnerItem.Logic is not FurnitureTeleportLogic partner
                || partner.GetPartnerId() != _ctx.ObjectId.Value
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
        _roomGrain
            ._grainFactory.GetRoomGrain(farRoomId)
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
        _roomGrain
            ._grainFactory.GetInventoryGrain(ownerId)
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

        if (formerPartnerId <= 0 || GetPartnerId() != formerPartnerId)
            return false;

        if (IsBusy)
            _letGoOfWhenFree = formerPartnerId;
        else
            LinkTo(0);

        return true;
    }

    public virtual async Task ReceiveArrivalAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        Hold(avatar);

        await SetStateAsync(TeleportStates.ACTIVE);

        Schedule(StepMs, OpenToLetOutAsync);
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

    private async Task WaitForApproachAsync(CancellationToken ct)
    {
        if (
            IsBusy
            || !TryGetAvatar(_approachingId, out var avatar)
            || !TryGetFrontIdx(out var frontIdx)
        )
        {
            _approachingId = null;

            return;
        }

        var map = MapModule;

        if (map.ToIdx(avatar.X, avatar.Y) == frontIdx && !avatar.IsWalking)
        {
            _approachingId = null;

            await StepInAsync(avatar, ct);

            return;
        }

        // Still on the way; anyone who stopped somewhere else, or took too long, changed
        // their mind.
        if (avatar.IsWalking && NowMs() < _waitUntilMs)
        {
            Schedule(RoomConfig.AvatarTickMs, WaitForApproachAsync);

            return;
        }

        _approachingId = null;
    }

    private async Task StepInAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        Hold(avatar);

        await SetStateAsync(TeleportStates.OPEN);

        var (x, y) = MapModule.GetTileXY(_ctx.GetTileIdx());

        if (!await AvatarModule.WalkAvatarToAsync(avatar, x, y, ct))
        {
            await CloseAndReleaseAsync();

            return;
        }

        _waitUntilMs = NowMs() + RoomConfig.TeleportWalkTimeoutMs;

        Schedule(RoomConfig.AvatarTickMs, WaitForInsideAsync);
    }

    private async Task WaitForInsideAsync(CancellationToken ct)
    {
        if (!TryGetOccupant(out var avatar))
        {
            await CloseAndReleaseAsync();

            return;
        }

        if (IsInside(avatar) && !avatar.IsWalking)
        {
            await SetStateAsync(TeleportStates.CLOSED);

            Schedule(StepMs, SendAsync);

            return;
        }

        if (avatar.IsWalking && NowMs() < _waitUntilMs)
        {
            Schedule(RoomConfig.AvatarTickMs, WaitForInsideAsync);

            return;
        }

        await CloseAndReleaseAsync();
    }

    private async Task SendAsync(CancellationToken ct)
    {
        if (!TryGetOccupant(out var avatar) || !IsInside(avatar))
        {
            await CloseAndReleaseAsync();

            return;
        }

        await SetStateAsync(TeleportStates.ACTIVE);

        var partnerId = GetPartnerId();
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
            Schedule(StepMs, token => ForwardAsync(player, otherRoomId, partnerId, token));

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

        await SetStateAsync(TeleportStates.CLOSED);
        await partner.ReceiveArrivalAsync(avatar, ct);
    }

    private async Task ForwardAsync(
        IRoomPlayer player,
        RoomId roomId,
        int partnerId,
        CancellationToken ct
    )
    {
        if (!TryGetOccupant(out var avatar) || !IsInside(avatar))
        {
            await CloseAndReleaseAsync();

            return;
        }

        // Told, not awaited: this runs in the room turn. The presence records that they arrive
        // through the other half, which also lets them past that room's door.
        _roomGrain
            ._grainFactory.ForwardPlayerToRoomAsync(
                player.PlayerId,
                roomId,
                new RoomEntrySnapshot
                {
                    Method = RoomEntryMethodType.Teleport,
                    TeleportId = partnerId,
                    SourceRoomId = _roomGrain.RoomId,
                },
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "teleport player {PlayerId} to room {RoomId}",
                player.PlayerId,
                roomId
            );

        _waitUntilMs = NowMs() + RoomConfig.TeleportForwardTimeoutMs;

        Schedule(StepMs, WaitForDepartureAsync);
    }

    private async Task WaitForDepartureAsync(CancellationToken ct)
    {
        // Gone to the other room: it shuts behind them.
        if (!TryGetOccupant(out var avatar))
        {
            await CloseAndReleaseAsync();

            return;
        }

        if (NowMs() < _waitUntilMs)
        {
            Schedule(StepMs, WaitForDepartureAsync);

            return;
        }

        // Still here: the other room would not take them (banned, full). Let them back out.
        await OpenToLetOutAsync(ct);
    }

    private async Task OpenToLetOutAsync(CancellationToken ct)
    {
        if (!TryGetOccupant(out _))
        {
            await CloseAndReleaseAsync();

            return;
        }

        await SetStateAsync(TeleportStates.OPEN);

        Schedule(StepMs, WalkOutAsync);
    }

    private async Task WalkOutAsync(CancellationToken ct)
    {
        if (
            !TryGetOccupant(out var avatar)
            || !IsInside(avatar)
            || !TryGetFrontIdx(out var frontIdx)
        )
        {
            await CloseAndReleaseAsync();

            return;
        }

        var (frontX, frontY) = MapModule.GetTileXY(frontIdx);

        // Someone standing in front blocks the way; the player stays inside and may walk off
        // once they are let go.
        if (!await AvatarModule.WalkAvatarToAsync(avatar, frontX, frontY, ct))
        {
            await CloseAndReleaseAsync();

            return;
        }

        _waitUntilMs = NowMs() + RoomConfig.TeleportWalkTimeoutMs;

        Schedule(RoomConfig.AvatarTickMs, WaitForOutsideAsync);
    }

    private async Task WaitForOutsideAsync(CancellationToken ct)
    {
        if (TryGetOccupant(out var avatar) && IsInside(avatar) && NowMs() < _waitUntilMs)
        {
            Schedule(RoomConfig.AvatarTickMs, WaitForOutsideAsync);

            return;
        }

        await CloseAndReleaseAsync();
    }

    private async Task CloseAndReleaseAsync()
    {
        Release();

        if (GetState() != TeleportStates.CLOSED)
            await SetStateAsync(TeleportStates.CLOSED);
    }

    private void Hold(IRoomAvatar avatar)
    {
        _occupantId = avatar.ObjectId;
        avatar.IsTeleporting = true;
    }

    private void Release()
    {
        if (TryGetOccupant(out var avatar))
            avatar.IsTeleporting = false;

        Free();
    }

    /// <summary>Holds nobody from here on, and lets go of a half it was asked to meanwhile.</summary>
    private void Free()
    {
        _occupantId = null;

        if (_letGoOfWhenFree == 0)
            return;

        // Unless it was pointed elsewhere while it waited.
        if (GetPartnerId() == _letGoOfWhenFree)
            LinkTo(0);

        _letGoOfWhenFree = 0;
    }

    private bool TryGetOccupant([NotNullWhen(true)] out IRoomAvatar? avatar) =>
        TryGetAvatar(_occupantId, out avatar);

    private bool TryGetAvatar(RoomObjectId? objectId, [NotNullWhen(true)] out IRoomAvatar? avatar)
    {
        avatar = null;

        return objectId is { } id && AvatarModule.TryGetAvatar(id, out avatar);
    }

    private bool IsInside(IRoomAvatar avatar) =>
        MapModule.ToIdx(avatar.X, avatar.Y) == _ctx.GetTileIdx();

    private bool TryGetFrontIdx(out int frontIdx) =>
        MapModule.TryGetTileInFront(_ctx.GetTileIdx(), _ctx.RoomObject.Rotation, out frontIdx);

    /// <summary>The item this half leads to (<c>~teleport.target_id</c>); 0 when it leads nowhere.</summary>
    public int PartnerItemId => GetPartnerId();

    /// <summary>
    /// Points this half at another item - what writing <c>~teleport.target_id</c> does (to another
    /// linker of the room, as the Wired Faculty describes it). Only this half changes.
    /// </summary>
    public void LinkTo(int itemId) =>
        _ctx.RoomObject.ExtraData.UpdateSection(
            RoomLinkerData.SECTION,
            new RoomLinkerData { ItemId = itemId }
        );

    private int GetPartnerId() =>
        FurnitureExtraDataSections
            .Read<RoomLinkerData>(
                _ctx.RoomObject.ExtraData,
                _ctx.Definition.ExtraData,
                RoomLinkerData.SECTION,
                Logger
            )
            ?.ItemId
        ?? 0;

    private void Schedule(int delayMs, Func<CancellationToken, Task> step) =>
        TimerSystem.Schedule(_ctx.ObjectId, delayMs, step);
}
