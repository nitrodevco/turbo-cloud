using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Players.Avatars;

namespace Turbo.PacketHandlers.Avatar;

/// <summary>
/// Client build 153's avatar switcher making another avatar. The window waits for the answer, and
/// on success asks at once to switch to it.
/// </summary>
public class CreateAvatarMessageHandler(IPlayerAvatarService avatars)
    : IMessageHandler<CreateAvatarMessage>
{
    public async ValueTask HandleAsync(
        CreateAvatarMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var result = await avatars
            .CreateAsync(
                ctx.PlayerId,
                new NewAvatar(
                    message.Name,
                    message.Gender,
                    message.Figure,
                    message.IsProfilePublic
                ),
                ctx.RemoteAddress,
                ct
            )
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new CreateAvatarResultMessageComposer
                {
                    Avatar = result.Created,
                    Failure = result.Failure,
                    RequestId = message.RequestId,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
