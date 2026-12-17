using Turbo.Primitives.Messages.Outgoing.Sound;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.Sound.Data;

namespace Turbo.Protocol.Serializers.Sound;

/// <summary>
/// A sound machine's songs. <paramref name="machineId"/> is the layout a client with
/// <c>trax_playlist_machine_id</c> reads: the machine's item id after the songs (build 137's
/// <c>PlayListMessageParser</c>). An older client reads no such integer.
/// </summary>
internal class PlayListMessageComposerSerializer(int header, bool machineId = false)
    : AbstractSerializer<PlayListMessageComposer>(header)
{
    private readonly bool _machineId = machineId;

    protected override void Serialize(IServerPacket packet, PlayListMessageComposer message)
    {
        packet.WriteInteger(message.SynchronizationCountMs).WriteInteger(message.Songs.Length);

        foreach (var song in message.Songs)
            PlayListEntrySerializer.Serialize(packet, song);

        if (_machineId)
            packet.WriteInteger(message.MachineId);
    }
}
