using System;
using Turbo.Primitives.Players;

namespace Turbo.Catalog.Grains;

internal sealed class PlayerRecyclerLiveState
{
    public required PlayerId PlayerId { get; init; }

    /// <summary>When the cool down of the last recycle ends; the default for none.</summary>
    public DateTimeOffset NextAllowedAt { get; set; }
}
