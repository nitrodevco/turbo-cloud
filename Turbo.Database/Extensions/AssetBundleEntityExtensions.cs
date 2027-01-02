using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Database.Extensions;

/// <summary>Asset bundle rows to snapshots, and the rows of the files staff or a pack gave.</summary>
public static class AssetBundleEntityExtensions
{
    /// <summary>
    /// The row as a snapshot; <paramref name="used"/> is whether the hotel names it, and
    /// <paramref name="ids"/> the numbers that load it (an effect's, a pet's types), which are
    /// rows of their own.
    /// </summary>
    public static AssetBundleSnapshot ToSnapshot(
        this AssetBundleEntity entity,
        bool used,
        ImmutableArray<int> ids
    ) =>
        new()
        {
            Kind = entity.Kind,
            Name = entity.Name,
            Revision = entity.Revision,
            Source = entity.Source,
            Hash = entity.Hash,
            Size = entity.Size,
            Ids = ids,
            Error = entity.Error,
            UpdatedAt = entity.UpdatedAt,
            Used = used,
        };

    /// <summary>
    /// Records the file just written as uploaded, over the row of its name when there is one: a
    /// publish sends what is recorded with its hash, and a sync leaves an upload alone.
    /// </summary>
    public static async Task<AssetBundleEntity> KeepUploadAsync(
        this TurboDbContext db,
        AssetBundleKind kind,
        string name,
        string hash,
        long size,
        DateTime at,
        CancellationToken ct
    )
    {
        var row = await db
            .AssetBundles.FirstOrDefaultAsync(x => x.Kind == kind && x.Name == name, ct)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new AssetBundleEntity
            {
                Kind = kind,
                Name = name,
                Source = AssetBundleSource.Upload,
            };
            db.AssetBundles.Add(row);
        }

        // An upload keeps what a Habbo library of the name is: its effect or pet type (their rows),
        // its parts (theirs), and what Habbo's effect map lists a dance library with.
        row.Source = AssetBundleSource.Upload;
        row.Revision = null;
        row.Hash = hash;
        row.Size = size;
        row.Error = null;
        row.Retry = false;
        row.UpdatedAt = at;

        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return row;
    }

    /// <summary>
    /// The files of <paramref name="kinds"/> a pack may hold: those of one of
    /// <paramref name="named"/> or numbered one of <paramref name="ids"/>, and, when both are
    /// null, the hotel's own: every one staff uploaded. Habbo's are Habbo's releases' to bring.
    /// </summary>
    public static async Task<List<AssetBundleEntity>> HeldAsync(
        this TurboDbContext db,
        IReadOnlyCollection<AssetBundleKind> kinds,
        IReadOnlyCollection<(AssetBundleKind Kind, string Name)>? named,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var query = db.AssetBundles.AsNoTracking().Where(x => kinds.Contains(x.Kind));

        if (named is null && ids is null)
            return await query
                .Where(x => x.Source == AssetBundleSource.Upload && x.Hash != null)
                .OrderBy(x => x.Kind)
                .ThenBy(x => x.Name)
                .ToListAsync(ct)
                .ConfigureAwait(false);

        var wanted = (named ?? []).ToHashSet();
        var names = wanted.Select(x => x.Name).Distinct(StringComparer.Ordinal).ToArray();
        var numbered = (ids ?? []).ToHashSet();

        return
        [
            .. (
                await query
                    .Where(x => names.Contains(x.Name) || numbered.Contains(x.Id))
                    .OrderBy(x => x.Id)
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            )
                // The database's collation folds case; a file's name is told apart exactly.
                .Where(x => numbered.Contains(x.Id) || wanted.Contains((x.Kind, x.Name))),
        ];
    }
}
