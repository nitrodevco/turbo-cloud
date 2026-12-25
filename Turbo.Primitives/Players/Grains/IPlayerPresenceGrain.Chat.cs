using System;
using System.Threading;
using System.Threading.Tasks;
using Orleans.Concurrency;

namespace Turbo.Primitives.Players.Grains;

public partial interface IPlayerPresenceGrain
{
    /// <summary>
    /// When the player's chat flood mute ends, null with none given. The room that gave it keeps
    /// it here, so the rooms they go to next hold them to it.
    /// </summary>
    [AlwaysInterleave]
    public Task<DateTime?> GetChatFloodMutedUntilAsync(CancellationToken ct);

    /// <summary>The player flooded a room's chat and is muted until <paramref name="untilUtc"/>.</summary>
    [AlwaysInterleave]
    public Task SetChatFloodMutedUntilAsync(DateTime untilUtc, CancellationToken ct);
}
