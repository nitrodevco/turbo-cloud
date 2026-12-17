using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>Opens a wired window for the user, or shows it again with what it holds now.</summary>
[GenerateSerializer, Immutable]
public sealed record WiredUiShowMessageComposer : IComposer
{
    [Id(0)]
    public required WiredUiSnapshot Ui { get; init; }
}
