using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredCinematicMessageComposerSerializer(int header)
    : AbstractSerializer<WiredCinematicMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, WiredCinematicMessageComposer message)
    {
        packet.WriteInteger(message.RoomId).WriteInteger(message.Operations.Length);

        foreach (var operation in message.Operations)
        {
            packet.WriteInteger((int)operation.Action).WriteInteger(operation.Params.Length);

            foreach (var param in operation.Params)
                packet.WriteInteger(param);

            if (operation.Action == WiredActionType.CINEMATIC_SPEECH)
                packet.WriteString(operation.Text);
        }
    }
}
