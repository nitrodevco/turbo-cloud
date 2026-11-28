using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Primitives.Messages.Outgoing.Avatar;

/// <summary>
/// The old names the player keeps reserved (client build 116's paid name change window), oldest
/// first. Also the answer to a release, which the client waits for.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record ReservedNamesMessageComposer : IComposer
{
    [Id(0)]
    public required ImmutableArray<ReservedNameSnapshot> Names { get; init; }
}
