using Turbo.Primitives.Messages.Outgoing.Sound;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Sound;

internal class OfficialSongIdMessageComposerSerializer(int header)
    : AbstractSerializer<OfficialSongIdMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        OfficialSongIdMessageComposer message
    ) => packet.WriteString(message.Code).WriteInteger(message.SongId);
}
