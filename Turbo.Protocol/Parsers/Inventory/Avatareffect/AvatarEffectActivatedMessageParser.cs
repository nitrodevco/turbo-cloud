using Turbo.Primitives.Messages.Incoming.Inventory.Avatareffect;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Parsers.Inventory.Avatareffect;

internal class AvatarEffectActivatedMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new AvatarEffectActivatedMessage { Type = packet.PopInt() };
}
