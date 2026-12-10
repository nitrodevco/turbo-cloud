using Turbo.Primitives.Messages.Incoming.Campaign;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Campaign;

/// <summary>The campaign's name, then the door's day index (AS3 OpenCampaignCalendarDoorComposer).</summary>
internal class OpenCampaignCalendarDoorMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new OpenCampaignCalendarDoorMessage
        {
            CampaignName = packet.PopString(),
            DayIndex = packet.PopInt(),
        };
}
