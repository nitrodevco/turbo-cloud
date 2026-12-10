using Turbo.Primitives.Messages.Incoming.Gifts;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Gifts;

internal class SetPhoneNumberVerificationStatusMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new SetPhoneNumberVerificationStatusMessage();
}
