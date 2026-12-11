using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Catalog.Snapshots;

/// <summary>
/// One level of the recycler's prize table: a recycle gives a prize of this level one time in
/// <see cref="Odds"/> (the client prints <c>1:Odds</c> above every level but the first).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record RecyclerPrizeLevelSnapshot
{
    [Id(0)]
    public required int Level { get; init; }

    [Id(1)]
    public required int Odds { get; init; }

    [Id(2)]
    public required ImmutableArray<RecyclerPrizeSnapshot> Prizes { get; init; }
}
