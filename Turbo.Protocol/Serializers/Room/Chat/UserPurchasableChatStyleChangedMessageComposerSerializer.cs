using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Room.Chat;

internal class UserPurchasableChatStyleChangedMessageComposerSerializer(int header)
    : AbstractSerializer<UserPurchasableChatStyleChangedMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        UserPurchasableChatStyleChangedMessageComposer message
    )
    {
        packet.WriteBoolean(message.Added).WriteInteger(message.ChatStyleId);
    }
}
