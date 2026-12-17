using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>Plays one Trax sample once, at the user's wired volume.</summary>
[GenerateSerializer, Immutable]
public sealed record WiredPlaySampleMessageComposer : IComposer
{
    [Id(0)]
    public required RoomId RoomId { get; init; }

    [Id(1)]
    public required int SampleId { get; init; }
}
