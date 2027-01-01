using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Players.Avatars;

namespace Turbo.PacketHandlers.Avatar;

/// <summary>Client build 153's avatar switcher opening: the avatars of the player's account.</summary>
public class GetAvatarListMessageHandler(IPlayerAvatarService avatars)
    : IMessageHandler<GetAvatarListMessage>
{
    public async ValueTask HandleAsync(
        GetAvatarListMessage message,
        MessageContext ctx,
        CancellationToken ct
    ) =>
        await ctx.SendComposerAsync(
                new AvatarListMessageComposer
                {
                    Roster = await avatars.GetRosterAsync(ctx.PlayerId, ct).ConfigureAwait(false),
                },
                ct
            )
            .ConfigureAwait(false);
}
