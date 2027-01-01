using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Primitives.Players.Snapshots;

/// <summary>A price taken for something not wholly handed over yet.</summary>
[GenerateSerializer, Immutable]
public sealed record OpenChargeSnapshot
{
    [Id(0)]
    public required PlayerId PlayerId { get; init; }

    /// <summary>The purchase's own cause, as it was charged under.</summary>
    [Id(1)]
    public required MovementCause Cause { get; init; }

    [Id(2)]
    public required ImmutableArray<WalletDebit> Price { get; init; }

    /// <summary>What it pays for, part by part; empty when it is one thing its maker knows.</summary>
    [Id(3)]
    public required ImmutableArray<OwedPart> Owed { get; init; }

    /// <summary>How many of the parts have been handed over.</summary>
    [Id(4)]
    public required int HandedOver { get; init; }
}
