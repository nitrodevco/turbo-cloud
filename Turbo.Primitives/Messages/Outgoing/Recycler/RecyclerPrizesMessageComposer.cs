using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Recycler;

/// <summary>The recycler's prize table (the client's <c>RecyclerLogic.storePrizeTable</c>).</summary>
[GenerateSerializer, Immutable]
public sealed record RecyclerPrizesMessageComposer : IComposer
{
    [Id(0)]
    public required ImmutableArray<RecyclerPrizeLevelSnapshot> Levels { get; init; }
}
