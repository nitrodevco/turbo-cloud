using Orleans;

namespace Turbo.Primitives.Players.Snapshots;

/// <summary>One avatar of an account, as the client's avatar switcher shows it.</summary>
[GenerateSerializer, Immutable]
public sealed record AccountAvatarSnapshot
{
    [Id(0)]
    public required PlayerId Id { get; init; }

    [Id(1)]
    public required string Name { get; init; }

    [Id(2)]
    public required string Figure { get; init; }
}
