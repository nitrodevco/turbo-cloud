using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Camera;
using Turbo.Primitives.Messages.Outgoing.Camera;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.PacketHandlers.Camera;

/// <summary>
/// "Buy photo poster furni": the player's last photo becomes a photo poster in their inventory for
/// the configured price, then <c>CameraPurchaseOKMessage</c>. The poster's state names the photo
/// (<see cref="CameraPhotoPoster"/>); the photo's extra data, which the client asks the extra data
/// service for, is kept beside its picture before the poster is made.
/// </summary>
public class PurchasePhotoMessageHandler(
    IGrainFactory grainFactory,
    CameraPhotoStore store,
    IFurnitureDefinitionProvider definitions,
    IOptions<CameraConfig> config,
    ILogger<PurchasePhotoMessageHandler> logger
) : IMessageHandler<PurchasePhotoMessage>
{
    private readonly CameraConfig _config = config.Value;

    public async ValueTask HandleAsync(
        PurchasePhotoMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var photo = store.GetLastPhoto(ctx.PlayerId.Value);
        var definition = definitions.TryGetDefinitionByName(_config.PhotoFurnitureName);

        if (photo is null || definition is null)
        {
            if (definition is null)
                logger.LogError(
                    "No furniture definition {Name} for camera photos",
                    _config.PhotoFurnitureName
                );

            return;
        }

        var creator = await grainFactory
            .GetPlayerGrain(ctx.PlayerId)
            .GetSummaryAsync(ct)
            .ConfigureAwait(false);

        var debits = new List<WalletDebitRequest>();

        if (_config.CreditPrice > 0)
            debits.Add(
                new WalletDebitRequest
                {
                    CurrencyKind = CurrencyKind.Credits,
                    Amount = _config.CreditPrice,
                }
            );

        if (_config.DucketPrice > 0)
            debits.Add(
                new WalletDebitRequest
                {
                    CurrencyKind = CurrencyKind.ActivityPoints((int)ActivityPointType.Duckets),
                    Amount = _config.DucketPrice,
                }
            );

        var cause = MovementCause.New(MovementCauses.CAMERA_PURCHASE, ctx.PlayerId.Value, photo.Id);

        var purchase = await grainFactory
            .BuyAsync(
                ctx.PlayerId,
                debits,
                cause,
                async posterCause =>
                {
                    await store
                        .SaveExtraDataAsync(
                            photo,
                            CameraPhotoPoster.ExtraDataOf(photo, ctx.PlayerId.Value, creator.Name),
                            ct
                        )
                        .ConfigureAwait(false);

                    var state = CameraPhotoPoster.StateOf(photo, DateTime.UtcNow);
                    var extraData = JsonSerializer.Serialize(
                        new Dictionary<string, object>
                        {
                            [ExtraDataSectionType.STUFF] = new { Data = state },
                        }
                    );

                    return await grainFactory
                        .GetInventoryGrain(ctx.PlayerId)
                        .GrantFurnitureAsync(definition.Id, extraData, posterCause, ct)
                        .ConfigureAwait(false);
                },
                logger,
                ct
            )
            .ConfigureAwait(false);

        if (!purchase.IsBought)
            return;

        await ctx.SendComposerAsync(new CameraPurchaseOKMessageComposer(), ct)
            .ConfigureAwait(false);
    }
}
