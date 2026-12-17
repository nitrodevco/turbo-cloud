using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Wired;

/// <summary>
/// One choice of a cutscene window. An empty id stands for the choice's place in the list,
/// counted from 1 (habbo-js 140 <c>UnknownClass_ece851.optionInputName</c>).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredUiOptionSnapshot
{
    [Id(0)]
    public required string OptionId { get; init; }

    [Id(1)]
    public required string Text { get; init; }
}
