using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Primitives.Messages.Incoming.Preferences;

public record SetKeyboardLayoutMessage : IMessageEvent
{
    public KeyboardLayoutType Layout { get; init; }
}
