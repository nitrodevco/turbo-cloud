using Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Primitives.Rooms.Snapshots.Wired;

/// <summary>
/// One item of a wired stack as the room lists them: a box, or on a virtual stack the antenna or
/// Link that stands there. <see cref="WiredType"/> is <c>None</c> for what is no box.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredStackItemSnapshot
{
    [Id(0)]
    public required int ItemId { get; init; }

    [Id(1)]
    public required int DefinitionId { get; init; }

    /// <summary>Its place in the stack, lowest first: a placed furni's height in hundredths.</summary>
    [Id(2)]
    public required int Position { get; init; }

    [Id(3)]
    public required WiredType WiredType { get; init; }

    [Id(4)]
    public required int WiredCode { get; init; }
}
