using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Users;

internal class ChangeEmailResultEventMessageComposerSerializer(int header)
    : AbstractSerializer<ChangeEmailResultEventMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        ChangeEmailResultEventMessageComposer message
    )
    {
        //
    }
}
