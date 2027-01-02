using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Gamedata.Assets;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Effects;

/// <summary>
/// <see cref="IAvatarEffectProvider"/> from the <c>avatar_effects</c> rows whose library is an
/// effect bundle with a file.
/// </summary>
internal sealed class AvatarEffectProvider(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    ILogger<IAvatarEffectProvider> logger
) : IAvatarEffectProvider
{
    private volatile Loaded _loaded = new([], FrozenDictionary<int, int?>.Empty);

    public ImmutableArray<int> Ids => _loaded.Ids;

    public bool Has(int effectId) => _loaded.Durations.ContainsKey(effectId);

    public int? DurationSecondsOf(int effectId) => _loaded.Durations.GetValueOrDefault(effectId);

    public async Task ReloadAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var libraries = (
            await dbCtx
                .AssetBundles.AsNoTracking()
                .Where(x => x.Kind == AssetBundleKind.Effect && x.Hash != null)
                .Select(x => x.Name)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToHashSet(AssetBundleNumbers.NAMES);
        var effects = (
            await dbCtx
                .AvatarEffects.AsNoTracking()
                .Select(x => new
                {
                    x.Id,
                    x.Library,
                    x.DurationSeconds,
                })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            .Where(x => libraries.Contains(x.Library))
            .ToList();

        _loaded = new Loaded(
            [.. effects.Select(x => x.Id).Order()],
            effects.ToFrozenDictionary(x => x.Id, x => x.DurationSeconds)
        );

        if (effects.Count == 0)
            logger.LogWarning(
                "The hotel has no avatar effects: no effect can be given until its effect libraries are synced or uploaded"
            );
        else
            logger.LogInformation("Loaded {Count} avatar effects", effects.Count);
    }

    private sealed record Loaded(ImmutableArray<int> Ids, FrozenDictionary<int, int?> Durations);
}
