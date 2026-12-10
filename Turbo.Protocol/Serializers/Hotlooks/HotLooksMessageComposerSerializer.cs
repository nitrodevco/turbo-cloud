using Turbo.Primitives.Messages.Outgoing.Hotlooks;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Hotlooks;

internal class HotLooksMessageComposerSerializer(int header)
    : AbstractSerializer<HotLooksMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, HotLooksMessageComposer message)
    {
        packet.WriteInteger(message.Looks.Count);

        foreach (var (gender, figure) in message.Looks)
            packet.WriteString(gender).WriteString(figure);
    }
}
