using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Messages.Incoming.Room.Furniture;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;

namespace Turbo.PacketHandlers.Room.Furniture;

/// <summary>
/// The info stand's relink dialog. The teleporter decides whether the two may be paired; the
/// dialog waits for the answer, so it is sent whatever came of it.
/// </summary>
public class RelinkTeleportMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<RelinkTeleportMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        RelinkTeleportMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var relinked = await ctx.InteractWithRoomItemAsync(
                _grainFactory,
                message.SourceItemId,
                new RelinkTeleportInteraction { TargetItemId = message.TargetItemId },
                ct
            )
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new TeleportRelinkResultMessageComposer
                {
                    Result = relinked
                        ? TeleportRelinkResultType.Success
                        : TeleportRelinkResultType.Failed,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
