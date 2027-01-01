using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Avatar;

internal class CheckUserNameResultMessageComposerSerializer(int header)
    : AbstractSerializer<CheckUserNameResultMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        CheckUserNameResultMessageComposer message
    )
    {
        packet.WriteInteger((int)message.Result);
        packet.WriteString(message.Name);
        packet.WriteInteger(message.Suggestions.Length);

        foreach (var suggestion in message.Suggestions)
            packet.WriteString(suggestion);

        if (message.IsPaidChange)
            packet.WriteBoolean(true);
    }
}
