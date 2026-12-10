using Turbo.Primitives.Messages.Outgoing.Help;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Help;

internal class QuizResultsMessageComposerSerializer(int header)
    : AbstractSerializer<QuizResultsMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, QuizResultsMessageComposer message)
    {
        //
    }
}
