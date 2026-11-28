using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Avatars;

/// <summary>
/// The collectibles a user wears, as the Users and UserChange packets carry them: the id of
/// their NFT avatar, empty when they wear none, and their numbered pieces of clothing: the
/// figure sets in their figure that they own with a number (<c>player_figure_sets</c>), which
/// the player grain reads with the figure and hands on in its summary. The hotel keeps no NFT
/// avatars, so the id is always empty (<c>docs/client-features.md</c>).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record AvatarCollectiblesSnapshot
{
    /// <summary>No NFT avatar and no numbered clothing.</summary>
    public static readonly AvatarCollectiblesSnapshot NONE = new();

    [Id(0)]
    public string NftAvatarId { get; init; } = string.Empty;

    [Id(1)]
    public ImmutableArray<AvatarCollectibleSnapshot> Items { get; init; } = [];
}
