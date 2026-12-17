using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.PacketHandlers.Room;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Messages.Incoming.Game.Lobby;

namespace Turbo.PacketHandlers.Game.Lobby;

/// <summary>
/// Opens a resolution furni on what its owner may pick or on how far they are, or picks the
/// achievement it stands for.
/// </summary>
public class GetResolutionAchievementsMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<GetResolutionAchievementsMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        GetResolutionAchievementsMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        await ctx.InteractWithRoomItemAsync(
                _grainFactory,
                message.ObjectId,
                new OpenResolutionInteraction { AchievementId = message.AchievementId },
                ct
            )
            .ConfigureAwait(false);
    }
}
