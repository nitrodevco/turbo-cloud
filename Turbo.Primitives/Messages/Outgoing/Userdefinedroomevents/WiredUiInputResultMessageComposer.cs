using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>
/// The answer to <c>WiredUiInput</c>. A window waits for it after a press: a dialog takes the next
/// press then, a cutscene closes when the press was accepted.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredUiInputResultMessageComposer : IComposer
{
    [Id(0)]
    public required RoomObjectId FurniId { get; init; }

    [Id(1)]
    public required int RequestId { get; init; }

    [Id(2)]
    public required string Input { get; init; }

    [Id(3)]
    public required WiredUiInputResultType Result { get; init; }

    [Id(4)]
    public required string Value { get; init; }
}
