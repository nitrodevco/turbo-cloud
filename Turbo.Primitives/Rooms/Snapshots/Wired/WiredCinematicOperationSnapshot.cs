using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Primitives.Rooms.Snapshots.Wired;

/// <summary>
/// One camera effect for a viewer's client: the code of the effect it comes from and the ints
/// that effect's client half reads (habbo-js 140 <c>UnknownClass_0e5e59</c>). Only Cinematic
/// Speech carries a text.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredCinematicOperationSnapshot
{
    [Id(0)]
    public required WiredActionType Action { get; init; }

    [Id(1)]
    public ImmutableArray<int> Params { get; init; } = [];

    [Id(2)]
    public string Text { get; init; } = string.Empty;
}
