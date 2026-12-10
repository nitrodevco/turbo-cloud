using Turbo.Primitives.Messages.Outgoing.Game.Directory;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Game.Directory;

internal class Game2GameStartedMessageComposerSerializer(int header)
    : AbstractSerializer<Game2GameStartedMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, Game2GameStartedMessageComposer message)
    {
        GameLobbyWriter.Write(packet, message.Lobby);
    }
}
