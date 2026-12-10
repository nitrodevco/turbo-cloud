using Turbo.Primitives.Messages.Incoming.Sound;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Sound;

public class GetSoundSettingsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) => new GetSoundSettingsMessage();
}
