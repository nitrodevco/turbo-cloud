using Turbo.Primitives.Messages.Outgoing.Inventory.Avatareffect;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Inventory.Avatareffect;

internal class AvatarEffectActivatedMessageComposerSerializer(int header)
    : AbstractSerializer<AvatarEffectActivatedMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        AvatarEffectActivatedMessageComposer message
    )
    {
        packet
            .WriteInteger(message.Type)
            .WriteInteger(message.Duration)
            .WriteBoolean(message.IsPermanent);
    }
}
