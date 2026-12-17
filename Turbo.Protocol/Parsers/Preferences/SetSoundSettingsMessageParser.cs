using Turbo.Primitives.Messages.Incoming.Preferences;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Preferences;

internal class SetSoundSettingsMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SetSoundSettingsMessage
        {
            GenericVolume = packet.PopInt(),
            FurniVolume = packet.PopInt(),
            TraxVolume = packet.PopInt(),
            WiredVolume = packet.Remaining > 0 ? packet.PopInt() : null,
        };
}
