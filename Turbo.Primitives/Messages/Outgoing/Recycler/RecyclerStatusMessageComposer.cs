using Orleans;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Recycler;

/// <summary>The recycler's status and cool down (the client's <c>RecyclerLogic.setSystemStatus</c>).</summary>
[GenerateSerializer, Immutable]
public sealed record RecyclerStatusMessageComposer : IComposer
{
    [Id(0)]
    public required RecyclerStatusSnapshot Status { get; init; }
}
