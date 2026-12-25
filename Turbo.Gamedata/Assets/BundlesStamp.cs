using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Assets;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// What bundles' rows stand at, cheaply: how many there are and when one last changed. Whatever
/// changes a row sets its <see cref="AssetBundleEntity.UpdatedAt"/>, so a bundle kept, changed or
/// removed changes this.
/// </summary>
internal sealed record BundlesStamp(int Count, DateTime? Latest)
{
    /// <summary>The stamp of these bundles, read before what is made from them.</summary>
    public static async Task<BundlesStamp> ReadAsync(
        IQueryable<AssetBundleEntity> bundles,
        CancellationToken ct
    )
    {
        var rows = bundles.AsNoTracking();

        return new BundlesStamp(
            await rows.CountAsync(ct).ConfigureAwait(false),
            await rows.MaxAsync(x => (DateTime?)x.UpdatedAt, ct).ConfigureAwait(false)
        );
    }
}
