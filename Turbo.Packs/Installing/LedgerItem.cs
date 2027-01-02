using System.Collections.Immutable;
using Turbo.Primitives.Packs.Enums;

namespace Turbo.Packs.Installing;

/// <summary>
/// What the ledger keeps of one item of a pack (<c>ContentPackItemEntity</c>, without what names
/// it): its state, the hash of the value the pack gave or found, the hotel's row, and what a
/// waiting item lacks or why one was refused.
/// </summary>
internal sealed record LedgerItem(
    PackItemState State,
    string? GivenHash,
    string? TargetId,
    ImmutableArray<string> Missing,
    string? Reason
);
