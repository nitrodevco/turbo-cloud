using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Room.Chat;

internal class SpecialSystemChatMessageComposerSerializer(int header)
    : AbstractSerializer<SpecialSystemChatMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        SpecialSystemChatMessageComposer message
    )
    {
        packet.WriteInteger(message.ObjectId).WriteInteger((int)message.ChatType);
    }
}
