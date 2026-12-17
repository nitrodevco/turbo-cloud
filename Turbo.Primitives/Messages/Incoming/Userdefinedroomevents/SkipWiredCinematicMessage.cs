using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;

/// <summary>"Skip" pressed: the user takes back the control of their camera.</summary>
public record SkipWiredCinematicMessage : IMessageEvent;
