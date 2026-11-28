using Turbo.Primitives.Messages.Incoming.Room.Avatar;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packets;

namespace Turbo.Revisions.Revision20260909.Parsers.Room.Avatar;

/// <summary>
/// Build 116's drag to turn (<c>UnknownLookToMessageComposer_d60056</c>, LookTo's body): the
/// tile next to the avatar in the direction it was dragged round to.
/// </summary>
internal class TurnToMessageParser : IParser
{
    public IMessageEvent Parse(IClientPacket packet) =>
        new TurnToMessage { X = packet.PopInt(), Y = packet.PopInt() };
}
