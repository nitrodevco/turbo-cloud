using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Operations.Configuration;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Snapshots;

namespace Turbo.Operations;

/// <summary>
/// Self donation is <c>:giveitem</c> aimed at oneself from a window: the same node
/// (<c>command.giveitem</c>), the same cap (<c>MaxGiveItemCount</c>) and the same movement cause.
/// Habbo keeps the tool to its sandbox hotels; here whoever may give items may use it.
/// </summary>
public sealed class SelfDonationService(
    IGrainFactory grainFactory,
    IFurnitureDefinitionProvider definitionProvider,
    IOptions<OperationsConfig> config,
    ILogger<SelfDonationService> logger
) : ISelfDonationService
{
    public async Task<SelfDonationResultType> DonateAsync(
        PlayerId playerId,
        ChestItemTypeSnapshot type,
        int amount,
        CancellationToken ct
    )
    {
        if (!await grainFactory.HasPermissionAsync(playerId, PermissionNodes.Command.GIVEITEM, ct))
            return SelfDonationResultType.NotAllowed;

        if (amount < 1 || amount > config.Value.MaxGiveItemCount)
            return SelfDonationResultType.Failed;

        var definition = definitionProvider.TryGetDefinitionBySprite(
            type.IsWallItem ? ProductType.Wall : ProductType.Floor,
            type.TypeId
        );

        if (definition is null)
            return SelfDonationResultType.Failed;

        // Every poster shares one sprite; the type's poster id says which one this is.
        var extraData =
            type.LegacyPosterId.Length > 0
            && ProductStuffData.IsNamedByProduct(definition.FurniCategory)
                ? ProductStuffData.ExtraData(type.LegacyPosterId)
                : null;
        var inventory = grainFactory.GetInventoryGrain(playerId);
        var cause = MovementCause.New(MovementCauses.STAFF_GIVE_ITEM, playerId.Value);
        var given = await Task.WhenAll(
            Enumerable
                .Range(0, amount)
                .Select(i =>
                    inventory.GrantFurnitureAsync(definition.Id, extraData, cause.StartingAt(i), ct)
                )
        );
        var count = given.Count(x => x is not null);

        logger.LogInformation(
            "Player {PlayerId} self donated {Count} of {Amount} x {Furni}",
            playerId,
            count,
            amount,
            definition.Name
        );

        return count > 0 ? SelfDonationResultType.Success : SelfDonationResultType.Failed;
    }
}
