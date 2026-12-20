using System.Collections.Immutable;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>What a pack holds of one section: the items that read, and what did not.</summary>
public sealed record ContentPack(
    ImmutableArray<ContentItem> Items,
    ImmutableArray<ContentFault> Faults
)
{
    public static readonly ContentPack Empty = new([], []);
}
