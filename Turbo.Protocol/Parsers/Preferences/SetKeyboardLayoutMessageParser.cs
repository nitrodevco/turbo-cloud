using Turbo.Primitives.Messages.Incoming.Preferences;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Protocol.Parsers.Preferences;

internal class SetKeyboardLayoutMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SetKeyboardLayoutMessage { Layout = (KeyboardLayoutType)packet.PopInt() };
}
