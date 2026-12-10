using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Avatar;

internal class ReservedNamesMessageComposerSerializer(int header)
    : AbstractSerializer<ReservedNamesMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, ReservedNamesMessageComposer message)
    {
        packet.WriteInteger(message.Names.Length);

        foreach (var name in message.Names)
            packet.WriteInteger(name.Id).WriteString(name.Name);
    }
}
