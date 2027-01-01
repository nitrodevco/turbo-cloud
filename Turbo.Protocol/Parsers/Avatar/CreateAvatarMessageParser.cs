using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Avatar;

internal class CreateAvatarMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new CreateAvatarMessage
        {
            Name = packet.PopString(),
            Gender = packet.PopString(),
            Figure = packet.PopString(),
            RoomType = packet.PopString(),
            IsProfilePublic = packet.PopBoolean(),
            RequestId = packet.PopInt(),
        };
}
