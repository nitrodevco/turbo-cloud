using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Players.Avatars;

namespace Turbo.PacketHandlers.Avatar;

/// <summary>
/// Client build 153's avatar switcher going on as another avatar: it is answered with a login
/// ticket, closes this connection and logs in again with it.
/// </summary>
public class SwitchAvatarMessageHandler(IPlayerAvatarService avatars)
    : IMessageHandler<SwitchAvatarMessage>
{
    public async ValueTask HandleAsync(
        SwitchAvatarMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var result = await avatars
            .SwitchAsync(ctx.PlayerId, message.AvatarId, ctx.RemoteAddress, ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new SwitchAvatarResultMessageComposer
                {
                    RequestId = message.RequestId,
                    Status = result.Status,
                    Ticket = result.Ticket,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
