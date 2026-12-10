using Turbo.Primitives.Messages.Outgoing.Quest;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Quest;

/// <summary>QuestMessageParser: the quest.</summary>
internal class QuestMessageComposerSerializer(int header)
    : AbstractSerializer<QuestMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, QuestMessageComposer message)
    {
        QuestSerializer.Write(packet, message.Quest);
    }
}
