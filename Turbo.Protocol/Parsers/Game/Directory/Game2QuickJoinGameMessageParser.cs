using Turbo.Primitives.Messages.Incoming.Game.Directory;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Game.Directory;

internal class Game2QuickJoinGameMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new Game2QuickJoinGameMessage();
}
