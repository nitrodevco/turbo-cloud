using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;

/// <summary>A cinematic speech card went away on the viewer's screen.</summary>
public record WiredCinematicSpeechDoneMessage : IMessageEvent
{
    public required RoomId RoomId { get; init; }

    /// <summary>The id the room gave the card when it showed it.</summary>
    public required int SpeechId { get; init; }

    public required WiredSpeechDoneReasonType Reason { get; init; }
}
