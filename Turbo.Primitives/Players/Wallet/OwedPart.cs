using Orleans;
using Turbo.Primitives.Players.Enums.Wallet;

namespace Turbo.Primitives.Players.Wallet;

/// <summary>
/// One part of what a charge pays for, with all it takes to hand it over later: the offer may
/// have changed or gone by then. Kept with the charge while it is open.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record OwedPart
{
    [Id(0)]
    public required OwedPartType Type { get; init; }

    /// <summary>The effect's id or the <see cref="Players.Enums.SubscriptionType"/>; 0 for the others.</summary>
    [Id(1)]
    public int Id { get; init; }

    /// <summary>The copies, days or furni; 0 for goods and a badge.</summary>
    [Id(2)]
    public int Amount { get; init; }

    /// <summary>The badge's code; empty for the others.</summary>
    [Id(3)]
    public string Code { get; init; } = string.Empty;
}
