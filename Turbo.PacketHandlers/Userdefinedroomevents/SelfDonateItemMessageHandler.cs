using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.WiredTrading;

namespace Turbo.PacketHandlers.Userdefinedroomevents;

/// <summary>
/// The self donation tool's "donate" (the client's <c>SelfDonationTool.onDonate</c>). The tool
/// waits for an answer whatever it is, so who may use it is the service's to say, not a gate
/// that drops the packet.
/// </summary>
public class SelfDonateItemMessageHandler(ISelfDonationService selfDonation)
    : IMessageHandler<SelfDonateItemMessage>
{
    public async ValueTask HandleAsync(
        SelfDonateItemMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var result = await selfDonation
            .DonateAsync(ctx.PlayerId, message.Type, message.Amount, ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(new SelfDonationResultMessageComposer { Result = result }, ct)
            .ConfigureAwait(false);
    }
}
