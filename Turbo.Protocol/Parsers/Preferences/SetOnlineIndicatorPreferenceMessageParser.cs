using Turbo.Primitives.Messages.Incoming.Preferences;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Preferences;

internal class SetOnlineIndicatorPreferenceMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SetOnlineIndicatorPreferenceMessage { Selection = packet.PopInt() };
}
