using Turbo.Primitives.Messages.Outgoing.Moderation;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Moderation;

internal class BanInfoMessageComposerSerializer(int header)
    : AbstractSerializer<BanInfoMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, BanInfoMessageComposer message)
    {
        // The parser's `target`, which nothing in the client reads.
        packet.WriteShort(0);
        packet.WriteString(message.Reason);
        packet.WriteInteger(message.SecondsLeft);
        packet.WriteString(message.Text);
    }
}
