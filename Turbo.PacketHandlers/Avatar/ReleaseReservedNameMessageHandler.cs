using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Players.NameChange;

namespace Turbo.PacketHandlers.Avatar;

/// <summary>
/// "Release name" in client build 116's paid name change window: the reserved names are sent
/// again whatever came of it, since the window waits for them.
/// </summary>
public class ReleaseReservedNameMessageHandler(IPlayerNameChangeService nameChanges)
    : IMessageHandler<ReleaseReservedNameMessage>
{
    public async ValueTask HandleAsync(
        ReleaseReservedNameMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var names = await nameChanges
            .ReleaseReservedNameAsync(ctx.PlayerId, message.ReservedNameId, ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(new ReservedNamesMessageComposer { Names = names }, ct)
            .ConfigureAwait(false);
    }
}
