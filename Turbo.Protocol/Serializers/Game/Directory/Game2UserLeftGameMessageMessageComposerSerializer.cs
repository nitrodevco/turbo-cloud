using Turbo.Primitives.Messages.Outgoing.Game.Directory;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Game.Directory;

internal class Game2UserLeftGameMessageMessageComposerSerializer(int header)
    : AbstractSerializer<Game2UserLeftGameMessageMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        Game2UserLeftGameMessageMessageComposer message
    )
    {
        packet.WriteInteger(message.PlayerId);
    }
}
