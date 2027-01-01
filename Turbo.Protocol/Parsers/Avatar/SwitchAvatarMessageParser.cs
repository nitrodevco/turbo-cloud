using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Avatar;

internal class SwitchAvatarMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SwitchAvatarMessage { RequestId = packet.PopInt(), AvatarId = packet.PopString() };
}
