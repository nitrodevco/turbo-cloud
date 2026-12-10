using Turbo.Primitives.Messages.Outgoing.Game.Directory;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Game.Directory;

internal class Game2JoiningGameFailedMessageMessageComposerSerializer(int header)
    : AbstractSerializer<Game2JoiningGameFailedMessageMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        Game2JoiningGameFailedMessageMessageComposer message
    )
    {
        packet.WriteInteger(message.Reason);
    }
}
