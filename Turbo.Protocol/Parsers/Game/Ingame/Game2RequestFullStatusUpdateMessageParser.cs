using Turbo.Primitives.Messages.Incoming.Game.Ingame;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Game.Ingame;

internal class Game2RequestFullStatusUpdateMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new Game2RequestFullStatusUpdateMessage();
}
