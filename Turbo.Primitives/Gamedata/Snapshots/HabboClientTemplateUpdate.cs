using Orleans;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>One library of Habbo's HTML client whose window templates wait to be taken in.</summary>
[GenerateSerializer, Immutable]
public sealed record HabboClientTemplateUpdate
{
    [Id(0)]
    public required string Library { get; init; }

    [Id(1)]
    public required HabboClientTemplateChange Change { get; init; }
}
