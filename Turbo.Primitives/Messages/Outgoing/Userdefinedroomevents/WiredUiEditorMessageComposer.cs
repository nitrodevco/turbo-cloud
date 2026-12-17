using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>The contents of a wired UI furni, for its window editor.</summary>
[GenerateSerializer, Immutable]
public sealed record WiredUiEditorMessageComposer : IComposer
{
    [Id(0)]
    public required WiredUiSnapshot Ui { get; init; }
}
