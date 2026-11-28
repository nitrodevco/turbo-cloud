using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Enums;

namespace Turbo.Primitives.Messages.Outgoing.Avatar;

/// <summary>The answer to <c>PurchaseNameChange</c> (client build 116).</summary>
[GenerateSerializer, Immutable]
public sealed record PaidNameChangeResultMessageComposer : IComposer
{
    [Id(0)]
    public required PaidNameChangeResultType Result { get; init; }

    /// <summary>The name the player has now on success, the one they asked for otherwise.</summary>
    [Id(1)]
    public required string Name { get; init; }
}
