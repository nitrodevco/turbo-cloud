using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A box holding a recycler prize (<see cref="EcotronBox"/>). A double-click opens the client's
/// box card, which prints the box's legacy stuff data, the date it was wrapped, and offers Open
/// only to the room's owner and to staff who control every room
/// (<c>FurnitureEcotronBoxWidgetHandler</c>); Open sends the gifts' <c>PresentOpen</c>. The box
/// opens at once, with no animation, for them and for the player whose box it is. The prize comes
/// out into the inventory of the box's owner, whoever opened it, and <c>PresentOpened</c> tells the
/// one who did what it was, which the card draws in place of the box. The card has no way to place
/// what came out, so the prize stays in the inventory.
/// </summary>
[RoomObjectLogic(EcotronBox.LOGIC_NAME)]
public class FurnitureEcotronBoxLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    // Its data is a date, never a state.
    protected override bool _emptyUntilStored => true;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public override async Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        if (interaction is not OpenPresentInteraction)
            return false;

        if (IsBorrowedOrTemporary)
            return Reject(ctx, interaction, "borrowed or temporary");

        if (!await IsItemOrRoomOwnerAsync(ctx))
            return Reject(ctx, interaction, "neither the box's owner nor the room's");

        // Released before the box goes: deleting a box that still holds its prize would drop the
        // prize back to whoever it was first given to, behind this inventory's back.
        var prize = await GrainFactory
            .GetInventoryGrain(_ctx.RoomObject.OwnerId)
            .UnwrapPresentAsync(
                _ctx.ObjectId,
                MovementCause.New(
                    MovementCauses.USE_ECOTRON_BOX,
                    ctx.PlayerId.Value,
                    _ctx.ObjectId.Value
                ),
                ct
            );

        if (prize is null)
        {
            Logger.LogWarning(
                "Ecotron box {ItemId} in room {RoomId} opened by player {PlayerId} holds nothing; it stays",
                _ctx.ObjectId,
                _ctx.RoomId,
                ctx.PlayerId
            );

            return false;
        }

        await ActionModule.DeleteItemByIdAsync(
            ctx,
            _ctx.ObjectId,
            MovementCause.New(MovementCauses.USE_ECOTRON_BOX, ctx.PlayerId, _ctx.ObjectId.Value),
            ct
        );

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new PresentOpenedMessageComposer
            {
                ItemType = prize.Definition.ProductType.ToLegacyString(),
                ClassId = prize.Definition.SpriteId,
                ProductCode = prize.Definition.Name,
                PlacedItemId = prize.ItemId,
                PlacedItemType = prize.Definition.ProductType,
                PlacedInRoom = false,
                PetFigureString = string.Empty,
            },
            ct
        );

        return true;
    }
}
