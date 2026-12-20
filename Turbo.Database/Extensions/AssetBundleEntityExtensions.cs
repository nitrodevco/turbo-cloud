using System.Collections.Immutable;
using Turbo.Database.Entities.Assets;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Database.Extensions;

/// <summary>Asset bundle rows to snapshots.</summary>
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
}
