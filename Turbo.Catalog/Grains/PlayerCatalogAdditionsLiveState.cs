using System.Collections.Generic;
using Turbo.Primitives.Players;

namespace Turbo.Catalog.Grains;

internal sealed class PlayerCatalogAdditionsLiveState
{
    public required PlayerId PlayerId { get; init; }

    /// <summary>The offers on the page when the player last opened it; empty until they do.</summary>
    public HashSet<int> SeenOfferIds { get; set; } = [];
}
