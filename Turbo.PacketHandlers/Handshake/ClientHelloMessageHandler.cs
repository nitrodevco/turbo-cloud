using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Handshake;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Tracking;

namespace Turbo.PacketHandlers.Handshake;

[AllowAnonymous]
public class ClientHelloMessageHandler(IClientTelemetry telemetry, IPacketProtocol protocol)
    : IMessageHandler<ClientHelloMessage>
{
    private readonly IClientTelemetry _telemetry = telemetry;
    private readonly IPacketProtocol _protocol = protocol;

    public async ValueTask HandleAsync(
        ClientHelloMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (message.Production is null)
        {
            await ctx.CloseSessionAsync("client hello without a production").ConfigureAwait(false);

            return;
        }

        // The server speaks one protocol. A client built for another reads none of it, so it is
        // told why and dropped instead of being left to fail on every packet.
        if (!string.Equals(message.Production, _protocol.Revision, StringComparison.Ordinal))
        {
            await ctx.SendComposerAsync(
                    new DisconnectReasonEventMessageComposer
                    {
                        Reason = DisconnectReasonEventMessageComposer.IncompatibleClientVersion,
                    },
                    ct
                )
                .ConfigureAwait(false);
            await ctx.CloseSessionAsync(
                    $"client hello names production {message.Production}, served is {_protocol.Revision}"
                )
                .ConfigureAwait(false);

            return;
        }

        ctx.SetClientFeatures(message.Features);
        _telemetry.RecordLoginStep(ctx.SessionKey, ctx.PlayerId, ClientLoginSteps.SOCKET_OK);

        await ValueTask.CompletedTask.ConfigureAwait(false);
    }
}
