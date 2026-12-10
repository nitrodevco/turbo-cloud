using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Avatar;

internal class ChangeUserNameResultMessageComposerSerializer(int header)
    : AbstractSerializer<ChangeUserNameResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        ChangeUserNameResultMessageComposer message
    )
    {
        packet.WriteInteger((int)message.Result);
        packet.WriteString(message.Name);
        packet.WriteInteger(message.Suggestions.Length);

        foreach (var suggestion in message.Suggestions)
            packet.WriteString(suggestion);
    }
}
