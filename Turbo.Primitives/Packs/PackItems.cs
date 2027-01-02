using System.Collections.Immutable;

namespace Turbo.Primitives.Packs;

/// <summary>What a pack holds of one section: the items that read, and what did not.</summary>
public sealed record PackItems(
    ImmutableArray<ContentItem> Items,
    ImmutableArray<ContentFault> Faults
)
{
    public static readonly PackItems Empty = new([], []);
}
