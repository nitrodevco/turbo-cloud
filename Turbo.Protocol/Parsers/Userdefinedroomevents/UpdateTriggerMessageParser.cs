using System;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Parsers.Userdefinedroomevents.Data;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class UpdateTriggerMessageParser : UpdateWiredDataParser, IParser
{
    public override Type UpdateMessageType => typeof(UpdateTriggerMessage);
}
