using Turbo.Primitives.Messages.Outgoing.Moderation;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Moderation;

internal class ModeratorMessageComposerSerializer(int header)
    : AbstractSerializer<ModeratorMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, ModeratorMessageComposer message)
    {
        packet.WriteString(message.Message).WriteString(message.Url);
    }
}
