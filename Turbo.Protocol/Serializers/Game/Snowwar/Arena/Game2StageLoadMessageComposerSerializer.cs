using Turbo.Primitives.Messages.Outgoing.Game.Snowwar.Arena;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Game.Snowwar.Arena;

internal class Game2StageLoadMessageComposerSerializer(int header)
    : AbstractSerializer<Game2StageLoadMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, Game2StageLoadMessageComposer message)
    {
        //
    }
}
