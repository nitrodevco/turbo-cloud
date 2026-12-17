using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Room.Session;

internal class ConfigurationItemStatesMessageComposerSerializer(int header)
    : AbstractSerializer<ConfigurationItemStatesMessageComposer>(header)
{
    protected override void Serialize(
        IServerPacket packet,
        ConfigurationItemStatesMessageComposer message
    )
    {
        packet
            .WriteBoolean(message.IsHanditemControlBlocked)
            .WriteBoolean(message.ChooserDisabled)
            .WriteBoolean(message.FreeFurniMovementsEnabled)
            .WriteBoolean(message.InvisibleFurni)
            // A fifth byte the client reads and keeps nothing of, zero in every official sample
            // (_-B4.as:50-65, WIN63-202610131318; build 140 still only skips it).
            .WriteBoolean(false)
            .WriteBoolean(message.PhotosDisabled);
    }
}
