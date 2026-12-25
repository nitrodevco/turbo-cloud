using System;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Players.Grains;

internal sealed partial class PlayerPresenceGrain
{
    public Task<DateTime?> GetChatFloodMutedUntilAsync(CancellationToken ct) =>
        Task.FromResult(_state.ChatFloodMutedUntilUtc);

    public Task SetChatFloodMutedUntilAsync(DateTime untilUtc, CancellationToken ct)
    {
        _state.ChatFloodMutedUntilUtc = untilUtc;

        return Task.CompletedTask;
    }
}
