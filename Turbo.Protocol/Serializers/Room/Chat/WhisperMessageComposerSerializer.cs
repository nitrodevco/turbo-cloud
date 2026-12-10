using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Room.Chat;

internal class WhisperMessageComposerSerializer(int header)
    : AbstractSerializer<WhisperMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, WhisperMessageComposer message) =>
        ChatMessagePayloadSerializer.Serialize(packet, message);
}
