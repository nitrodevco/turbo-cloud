using System;
using System.Collections.Generic;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Parsers.Userdefinedroomevents.Data;

namespace Turbo.Protocol.Parsers.Userdefinedroomevents;

internal class UpdateSelectorMessageParser : UpdateWiredDataParser, IParser
{
    public override List<object> GetRequiredDefinitionSpecifics() => [true, true];

    public override Type UpdateMessageType => typeof(UpdateSelectorMessage);
}
