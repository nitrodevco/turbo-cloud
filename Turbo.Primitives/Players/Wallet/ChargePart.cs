using Orleans;

namespace Turbo.Primitives.Players.Wallet;

/// <summary>
/// Which part of what an open charge paid for a call hands over. The parts of one charge are
/// handed over in order, each once: the transaction that makes a part also counts it on the
/// charge, and the last one closes it (<c>HandOverPaid</c>, docs/purchases.md).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record ChargePart([property: Id(0)] int Index, [property: Id(1)] int Count)
{
    /// <summary>The whole of what was paid for, handed over by one call.</summary>
    public static ChargePart Whole { get; } = new(0, 1);

    public bool IsLast => Index >= Count - 1;
}
