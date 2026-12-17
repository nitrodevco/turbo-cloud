using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class WiredCinematicSpeechDoneMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new WiredCinematicSpeechDoneMessage
        {
            RoomId = packet.PopInt(),
            SpeechId = packet.PopInt(),
            Reason = (WiredSpeechDoneReasonType)packet.PopInt(),
        };
}
