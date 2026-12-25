using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A wrapped gift. The map data carries what the client shows (sender, note); the extra data's
/// <see cref="PresentStorage.SECTION"/> the box and ribbon it is drawn with. The wrapped item is
/// the furniture row this present holds. Opening is Habbo's: the present turns to its opening
/// state (<see cref="PresentStates.OPENING"/>, the gift wrapped box's glow and confetti) for
/// <c>PresentOpenMs</c>; then that row is released into the opener's inventory, the wrapping is
/// destroyed, a floor item is placed where the present stood (or a wall item left in the
/// inventory), and the opener is told what they got.
/// <para>
/// Nothing leaves the present until the opening has played, so a present picked up or a room
/// unloaded meanwhile is still whole; it is drawn wrapped again whenever it is next loaded.
/// A badge a staff gift gives (<see cref="PresentStorage.BadgeCode"/>) comes out with what it
/// holds, just before its card, as Habbo's badge notice does. Given as the opening started, it was
/// kept by a player who picked the present up before it opened, and the present, still whole,
/// gave it again to everyone it was traded to.
/// </para>
/// <para>
/// A gifted membership (<see cref="PresentStorage.Membership"/>) is no item: the wrapping is used
/// up, the opener is given the days or the furni limit, and nothing is placed.
/// </para>
/// </summary>
[RoomObjectLogic(PresentData.LOGIC_NAME)]
public class FurniturePresentLogic : FurnitureFloorLogic
{
    protected override StuffDataType _stuffDataType => StuffDataType.MapKey;

    /// <summary>The opening is playing; another open is refused until it is over.</summary>
    private bool _opening;

    public FurniturePresentLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
        : base(stuffDataFactory, ctx)
    {
        // An opening cut short (a pickup, a room unload) left its state behind.
        if (StuffData.GetLegacyString() == PresentStates.OPENING.ToString())
            StuffData.SetState(PresentStates.CLOSED.ToString());
    }

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public override async Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        if (interaction is not OpenPresentInteraction)
            return false;

        if (!IsOwnedOutrightBy(ctx))
            return Reject(ctx, interaction, "not the owner, or borrowed or temporary");

        if (_opening)
            return Reject(ctx, interaction, "already opening");

        _opening = true;

        await SetStateAsync(PresentStates.OPENING);

        TimerSystem.Schedule(_ctx.ObjectId, RoomConfig.PresentOpenMs, token =>
            OpenedAsync(ctx, token)
        );

        return true;
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);
        _opening = false;

        return base.OnPickupAsync(ctx, ct);
    }

    /// <summary>
    /// The badge a staff gift gives, if it gives one. A failure is logged and the present opens
    /// anyway: what it holds is worth more than the badge, which staff can give again by hand.
    /// </summary>
    private async Task GiveBadgeAsync(ActionContext ctx, CancellationToken ct)
    {
        if (ReadStorage()?.BadgeCode is not { Length: > 0 } badgeCode)
            return;

        try
        {
            await GrainFactory.GetPlayerBadgeGrain(ctx.PlayerId).GiveBadgeAsync(badgeCode, ct);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Present {ItemId} in room {RoomId} could not give badge {BadgeCode} to player {PlayerId}",
                _ctx.ObjectId,
                _ctx.RoomId,
                badgeCode,
                ctx.PlayerId
            );
        }
    }

    /// <summary>The opening has played: what the present holds comes out and the wrapping goes.</summary>
    private async Task OpenedAsync(ActionContext ctx, CancellationToken ct)
    {
        if (ReadStorage()?.Membership is { } membership)
        {
            await OpenedMembershipAsync(ctx, membership, ct);

            return;
        }

        // Released before the wrapping goes: deleting a present that still holds its item would
        // drop the item back to whoever it was first given to, behind this inventory's back.
        var wrapped = await GrainFactory
            .GetInventoryGrain(ctx.PlayerId)
            .UnwrapPresentAsync(
                _ctx.ObjectId,
                MovementCause.New(
                    MovementCauses.USE_PRESENT,
                    ctx.PlayerId.Value,
                    _ctx.ObjectId.Value
                ),
                ct
            );

        if (wrapped is null)
        {
            Logger.LogWarning(
                "Present {ItemId} in room {RoomId} opened by player {PlayerId} holds nothing; it stays wrapped",
                _ctx.ObjectId,
                _ctx.RoomId,
                ctx.PlayerId
            );

            _opening = false;

            await SetStateAsync(PresentStates.CLOSED);

            return;
        }

        var (x, y, rotation) = (_ctx.RoomObject.X, _ctx.RoomObject.Y, _ctx.RoomObject.Rotation);

        // The wrapping goes first so the tile is free for what was inside.
        await ActionModule.DeleteItemByIdAsync(
            ctx,
            _ctx.ObjectId,
            MovementCause.New(MovementCauses.USE_PRESENT, ctx.PlayerId, _ctx.ObjectId.Value),
            ct
        );

        var placedInRoom = false;

        if (wrapped.Definition.ProductType == ProductType.Floor)
        {
            try
            {
                placedInRoom = await ActionModule.PlaceFloorItemAsync(
                    ctx,
                    wrapped,
                    x,
                    y,
                    rotation,
                    ct
                );
            }
            catch (TurboException ex)
            {
                // Nothing fits where the present stood; the item stays in the inventory.
                Logger.LogDebug(
                    ex,
                    "Unwrapped item {ItemId} could not be placed in room {RoomId}; it stays in the inventory",
                    wrapped.ItemId,
                    _ctx.RoomId
                );
            }
        }

        // Habbo's staff gift says "you got a new badge" before the card.
        await GiveBadgeAsync(ctx, ct);

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new PresentOpenedMessageComposer
            {
                ItemType = wrapped.Definition.ProductType.ToLegacyString(),
                ClassId = wrapped.Definition.SpriteId,
                ProductCode = wrapped.Definition.Name,
                PlacedItemId = wrapped.ItemId,
                PlacedItemType = wrapped.Definition.ProductType,
                PlacedInRoom = placedInRoom,
                PetFigureString = string.Empty,
            },
            ct
        );
    }

    /// <summary>
    /// A membership comes out: the wrapping goes first, written before anything is given, so a crash
    /// in between can't leave a present to open again. When it can't be given the present goes back
    /// to its owner's inventory, still whole.
    /// </summary>
    private async Task OpenedMembershipAsync(
        ActionContext ctx,
        PresentMembership membership,
        CancellationToken ct
    )
    {
        if (
            !await ActionModule.DeleteItemByIdAsync(
                ctx,
                _ctx.ObjectId,
                MovementCause.New(MovementCauses.USE_PRESENT, ctx.PlayerId, _ctx.ObjectId.Value),
                ct
            )
        )
            return;

        // The present is gone from here on, so a room that closes meanwhile must not cancel what it
        // owes.
        if (!await GiveMembershipAsync(ctx, membership))
        {
            await ActionModule.GiveBackUsedItemAsync(_ctx.RoomObject, CancellationToken.None);

            return;
        }

        // The client has a card of its own for Habbo Club ("h"), and knows a Builders Club product by
        // its code. Which type Habbo gives that one is not known; it can't be "h", whose card says
        // Habbo Club whatever the code.
        var type =
            membership.Subscription == SubscriptionType.HabboClub
                ? ProductType.HabboClub
                : ProductType.Floor;

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new PresentOpenedMessageComposer
            {
                ItemType = type.ToLegacyString(),
                ClassId = -1,
                ProductCode = membership.ProductCode,
                PlacedItemId = 0,
                PlacedItemType = type,
                PlacedInRoom = false,
                PetFigureString = string.Empty,
            },
            ct
        );
    }

    /// <summary>Whether the opener was given the membership; a refusal or a failure is logged.</summary>
    private async Task<bool> GiveMembershipAsync(ActionContext ctx, PresentMembership membership)
    {
        var subscriptions = GrainFactory.GetPlayerSubscriptionGrain(ctx.PlayerId);

        try
        {
            // A gift, so the days count as given and not as bought (ExtendPurchasedAsync).
            if (membership.Days > 0)
                await subscriptions.ExtendAsync(
                    membership.Subscription,
                    membership.Days,
                    CancellationToken.None
                );
            else if (
                !await subscriptions.RaiseFurniLimitAsync(
                    membership.FurniLimitIncrease,
                    CancellationToken.None
                )
            )
                return false;
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Present {ItemId} in room {RoomId} could not give {ProductCode} to player {PlayerId}; it goes back to its owner",
                _ctx.ObjectId,
                _ctx.RoomId,
                membership.ProductCode,
                ctx.PlayerId
            );

            return false;
        }

        return true;
    }

    /// <summary>The box and ribbon, which the client reads beside the map data to draw the present.</summary>
    public override int GetObjectExtra() => ReadStorage()?.GetObjectExtra() ?? 0;

    private PresentStorage? ReadStorage() =>
        FurnitureExtraDataSections.Read<PresentStorage>(
            _ctx.RoomObject.ExtraData,
            PresentStorage.SECTION,
            Logger
        );
}
