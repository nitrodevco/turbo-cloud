using Turbo.Primitives.Messages.Incoming.Tracking;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Tracking;

internal class LatencyPingReportMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new LatencyPingReportMessage
        {
            AverageLatency = packet.PopInt(),
            ValidPingAverage = packet.PopInt(),
            NumPings = packet.PopInt(),
        };
}
