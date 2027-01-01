using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Messages.Outgoing.Avatar;

[GenerateSerializer, Immutable]
public sealed record CheckUserNameResultMessageComposer : IComposer
{
    [Id(0)]
    public required NameCheckResult Result { get; init; }

    [Id(1)]
    public required string Name { get; init; }

    [Id(2)]
    public ImmutableArray<string> Suggestions { get; init; } = [];

    /// <summary>
    /// Answers a check that said it was for a paid name change; client build 153 gives the answer
    /// only to the window that asked. Written only when true.
    /// </summary>
    [Id(3)]
    public bool IsPaidChange { get; init; }
}
