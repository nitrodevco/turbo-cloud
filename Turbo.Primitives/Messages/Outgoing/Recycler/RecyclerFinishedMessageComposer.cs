using Orleans;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Recycler;

/// <summary>How a recycle ended (the client's <c>RecyclerLogic.setFinished</c>).</summary>
[GenerateSerializer, Immutable]
public sealed record RecyclerFinishedMessageComposer : IComposer
{
    [Id(0)]
    public required RecyclerResultSnapshot Result { get; init; }
}
