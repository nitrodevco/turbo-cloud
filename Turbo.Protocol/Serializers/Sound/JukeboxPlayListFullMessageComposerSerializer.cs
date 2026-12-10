using Turbo.Primitives.Messages.Outgoing.Sound;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Sound;

internal class JukeboxPlayListFullMessageComposerSerializer(int header)
    : AbstractSerializer<JukeboxPlayListFullMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        JukeboxPlayListFullMessageComposer message
    )
    {
        // The packet is the whole message: JukeboxPlayListFullMessageParser reads nothing.
    }
}
