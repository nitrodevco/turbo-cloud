using Turbo.Primitives.Messages.Incoming.Camera;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Camera;

internal class RequestCameraConfigurationMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new RequestCameraConfigurationMessage();
}
