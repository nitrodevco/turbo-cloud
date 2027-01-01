using System.Globalization;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Avatar;

internal class CreateAvatarResultMessageComposerSerializer(int header)
    : AbstractSerializer<CreateAvatarResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        CreateAvatarResultMessageComposer message
    )
    {
        if (message.Avatar is { } avatar)
        {
            AccountAvatarSerializer.Serialize(packet, avatar);
        }
        else
        {
            packet.WriteString(((int)message.Failure).ToString(CultureInfo.InvariantCulture));
            packet.WriteString(string.Empty);
            packet.WriteString(string.Empty);
        }

        packet.WriteInteger(message.RequestId);
    }
}
