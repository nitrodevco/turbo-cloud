using Turbo.Primitives.Messages.Outgoing.Game.Directory;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Game.Directory;

internal class Game2AccountGameStatusMessageMessageComposerSerializer(int header)
    : AbstractSerializer<Game2AccountGameStatusMessageMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        Game2AccountGameStatusMessageMessageComposer message
    )
    {
        packet
            .WriteInteger(message.Status.GameTypeId)
            .WriteInteger(message.Status.FreeGamesLeft)
            .WriteInteger(message.Status.GamesPlayedTotal);
    }
}
