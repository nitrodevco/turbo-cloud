using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Players.NameChange;

namespace Turbo.PacketHandlers.Avatar;

/// <summary>
/// Client build 116's paid name change. The window waits for the answer, so it is always sent; on
/// success the client asks for its user object again, which carries the new offer and reserved
/// names with it.
/// </summary>
public class PurchaseNameChangeMessageHandler(IPlayerNameChangeService nameChanges)
    : IMessageHandler<PurchaseNameChangeMessage>
{
    public async ValueTask HandleAsync(
        PurchaseNameChangeMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var result = await nameChanges
            .ChangeNameAsync(ctx.PlayerId, message.Name, ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new PaidNameChangeResultMessageComposer
                {
                    Result = result,
                    Name = message.Name.Trim(),
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
