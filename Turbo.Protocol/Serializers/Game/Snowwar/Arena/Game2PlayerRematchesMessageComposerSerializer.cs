using Turbo.Primitives.Messages.Outgoing.Game.Snowwar.Arena;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Game.Snowwar.Arena;

internal class Game2PlayerRematchesMessageComposerSerializer(int header)
    : AbstractSerializer<Game2PlayerRematchesMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        Game2PlayerRematchesMessageComposer message
    )
    {
        //
    }
}
