using System;
using System.Collections.Immutable;
using Turbo.Primitives.Messages.Incoming.Turbo;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Capabilities;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Turbo;

internal class TurboClientCapabilitiesMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet)
    {
        var count = Math.Clamp(packet.PopInt(), 0, ClientCapabilities.MAX_REQUESTED);
        var capabilities = ImmutableArray.CreateBuilder<ClientCapabilitySnapshot>();

        for (var i = 0; i < count; i++)
            capabilities.Add(
                new ClientCapabilitySnapshot
                {
                    Name = packet.PopString(),
                    Version = packet.PopInt(),
                }
            );

        // A client older than the build name ends its request with the list.
        var build = packet.End ? string.Empty : packet.PopString();

        return new TurboClientCapabilitiesMessage
        {
            Capabilities = capabilities.ToImmutable(),
            Build =
                build.Length <= ClientCapabilities.MAX_BUILD_LENGTH
                    ? build
                    : build[..ClientCapabilities.MAX_BUILD_LENGTH],
        };
    }
}
