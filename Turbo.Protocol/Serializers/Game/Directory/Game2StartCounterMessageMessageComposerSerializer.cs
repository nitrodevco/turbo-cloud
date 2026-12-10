using Turbo.Primitives.Messages.Outgoing.Game.Directory;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Game.Directory;

internal class Game2StartCounterMessageMessageComposerSerializer(int header)
    : AbstractSerializer<Game2StartCounterMessageMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        Game2StartCounterMessageMessageComposer message
    )
    {
        packet.WriteInteger(message.CountDownLength);
    }
}
