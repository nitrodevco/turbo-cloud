using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Camera;
using Turbo.Primitives.Messages.Outgoing.Camera;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Quests;

namespace Turbo.PacketHandlers.Camera;

/// <summary>
/// "Publish on web": the player's last photo is published for the configured duckets, at most one
/// per <see cref="CameraConfig.PublishCooldownSeconds"/>; <c>CameraPublishStatusMessage</c> answers
/// with the photo's id, or the seconds left to wait.
/// </summary>
public class PublishPhotoMessageHandler(
    IGrainFactory grainFactory,
    CameraPhotoStore store,
    IOptions<CameraConfig> config,
    ILogger<PublishPhotoMessageHandler> logger
) : IMessageHandler<PublishPhotoMessage>
{
    private readonly CameraConfig _config = config.Value;

    public async ValueTask HandleAsync(
        PublishPhotoMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var photo = store.GetLastPhoto(ctx.PlayerId.Value);

        if (photo is null)
            return;

        var wait = store.SecondsUntilPublish(ctx.PlayerId.Value);

        if (wait > 0)
        {
            await ctx.SendComposerAsync(
                    new CameraPublishStatusMessageComposer { IsOk = false, SecondsToWait = wait },
                    ct
                )
                .ConfigureAwait(false);

            return;
        }

        List<WalletDebitRequest> price =
            _config.PublishDucketPrice > 0
                ?
                [
                    new()
                    {
                        CurrencyKind = CurrencyKind.ActivityPoints((int)ActivityPointType.Duckets),
                        Amount = _config.PublishDucketPrice,
                    },
                ]
                : [];
        var purchase = await grainFactory
            .BuyUnrecordedAsync(
                ctx.PlayerId,
                price,
                MovementCause.New(MovementCauses.CAMERA_PUBLISH, ctx.PlayerId.Value),
                _ =>
                {
                    store.MarkPublished(ctx.PlayerId.Value);

                    return Task.FromResult<CameraPhoto?>(photo);
                },
                logger,
                ct
            )
            .ConfigureAwait(false);

        if (!purchase.IsBought)
            return;

        grainFactory.CountRewardTrackAction(
            ctx.PlayerId,
            RewardTrackActionTypes.PUBLISH_PICTURE,
            logger
        );

        await ctx.SendComposerAsync(
                new CameraPublishStatusMessageComposer
                {
                    IsOk = true,
                    SecondsToWait = 0,
                    ExtraDataId = photo.Id,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
