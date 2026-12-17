using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.PacketHandlers.Room;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Messages.Incoming.Game.Lobby;

namespace Turbo.PacketHandlers.Game.Lobby;

/// <summary>
/// Drops the resolution a furni runs, so its owner may pick another achievement.
/// </summary>
public class ResetResolutionAchievementMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<ResetResolutionAchievementMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        ResetResolutionAchievementMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        await ctx.InteractWithRoomItemAsync(
                _grainFactory,
                message.ObjectId,
                new ResetResolutionInteraction(),
                ct
            )
            .ConfigureAwait(false);
    }
}
