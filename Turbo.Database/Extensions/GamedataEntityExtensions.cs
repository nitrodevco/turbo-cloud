using System;
using System.Linq;
using System.Linq.Expressions;
using Turbo.Database.Entities.Gamedata;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Database.Extensions;

/// <summary>Gamedata rows to snapshots.</summary>
public static class GamedataEntityExtensions
{
    private static readonly Projection<HabboReleaseEntity, HabboReleaseSnapshot> RELEASE = new(
        entity => new HabboReleaseSnapshot
        {
            Id = entity.Id,
            Domain = entity.Domain,
            Revision = entity.Revision,
            FurnitureDataHash = entity.FurnitureDataHash,
            FurnitureCount = entity.FurnitureCount,
            FoundAt = entity.CreatedAt,
            CheckedAt = entity.CheckedAt,
            ImportedAt = entity.ImportedAt,
            HabboHash = entity.HabboHash,
        }
    );

    private static readonly Projection<HabboTextVersionEntity, HabboTextVersionSnapshot> TEXTS =
        new(entity => new HabboTextVersionSnapshot
        {
            Id = entity.Id,
            Domain = entity.Domain,
            Hash = entity.Hash,
            TextCount = entity.TextCount,
            FoundAt = entity.CreatedAt,
            CheckedAt = entity.CheckedAt,
            ImportedAt = entity.ImportedAt,
            HabboHash = entity.HabboHash,
        });

    private static readonly Projection<
        HabboVariableVersionEntity,
        HabboVariableVersionSnapshot
    > VARIABLES = new(entity => new HabboVariableVersionSnapshot
    {
        Id = entity.Id,
        Domain = entity.Domain,
        Hash = entity.Hash,
        VariableCount = entity.VariableCount,
        FoundAt = entity.CreatedAt,
        CheckedAt = entity.CheckedAt,
        ImportedAt = entity.ImportedAt,
        HabboHash = entity.HabboHash,
    });

    private static readonly Projection<
        HabboProductVersionEntity,
        HabboProductVersionSnapshot
    > PRODUCTS = new(entity => new HabboProductVersionSnapshot
    {
        Id = entity.Id,
        Domain = entity.Domain,
        Hash = entity.Hash,
        ProductCount = entity.ProductCount,
        FoundAt = entity.CreatedAt,
        CheckedAt = entity.CheckedAt,
        ImportedAt = entity.ImportedAt,
        HabboHash = entity.HabboHash,
    });

    private static readonly Projection<
        HabboFigureVersionEntity,
        HabboFigureVersionSnapshot
    > FIGURES = new(entity => new HabboFigureVersionSnapshot
    {
        Id = entity.Id,
        Domain = entity.Domain,
        Hash = entity.Hash,
        SetCount = entity.SetCount,
        ColorCount = entity.ColorCount,
        FoundAt = entity.CreatedAt,
        CheckedAt = entity.CheckedAt,
        ImportedAt = entity.ImportedAt,
        HabboHash = entity.HabboHash,
    });

    public static HabboReleaseSnapshot ToSnapshot(this HabboReleaseEntity entity) =>
        RELEASE.Read(entity);

    public static IQueryable<HabboReleaseSnapshot> ToSnapshots(
        this IQueryable<HabboReleaseEntity> rows
    ) => rows.Select(RELEASE.Of);

    /// <param name="changeCount">The changes the set has; what it had counts once they were deleted.</param>
    public static GamedataChangeSetSnapshot ToSnapshot(
        this GamedataChangeSetEntity entity,
        int changeCount
    ) =>
        new()
        {
            Id = entity.Id,
            Kind = entity.Kind,
            Summary = entity.Summary,
            PlayerId = entity.PlayerEntityId,
            ReleaseId = entity.HabboReleaseEntityId,
            RevertsId = entity.RevertsEntityId,
            RolledBackById = entity.RolledBackByEntityId,
            ChangeCount = entity.TrimmedChangeCount ?? changeCount,
            CreatedAt = entity.CreatedAt,
            DetailsDeleted = entity.TrimmedChangeCount is not null,
        };

    public static GamedataChangeSnapshot ToSnapshot(this GamedataChangeEntity entity) =>
        new()
        {
            RecordType = entity.RecordType,
            RecordId = entity.RecordId,
            Label = entity.Label,
            Before = entity.Before,
            After = entity.After,
        };

    public static HabboTextVersionSnapshot ToSnapshot(this HabboTextVersionEntity entity) =>
        TEXTS.Read(entity);

    public static IQueryable<HabboTextVersionSnapshot> ToSnapshots(
        this IQueryable<HabboTextVersionEntity> rows
    ) => rows.Select(TEXTS.Of);

    public static HabboVariableVersionSnapshot ToSnapshot(this HabboVariableVersionEntity entity) =>
        VARIABLES.Read(entity);

    public static IQueryable<HabboVariableVersionSnapshot> ToSnapshots(
        this IQueryable<HabboVariableVersionEntity> rows
    ) => rows.Select(VARIABLES.Of);

    public static HabboProductVersionSnapshot ToSnapshot(this HabboProductVersionEntity entity) =>
        PRODUCTS.Read(entity);

    public static IQueryable<HabboProductVersionSnapshot> ToSnapshots(
        this IQueryable<HabboProductVersionEntity> rows
    ) => rows.Select(PRODUCTS.Of);

    public static HabboFigureVersionSnapshot ToSnapshot(this HabboFigureVersionEntity entity) =>
        FIGURES.Read(entity);

    public static IQueryable<HabboFigureVersionSnapshot> ToSnapshots(
        this IQueryable<HabboFigureVersionEntity> rows
    ) => rows.Select(FIGURES.Of);

    public static GamedataFileSnapshot ToSnapshot(this GamedataBuildEntity entity) =>
        new()
        {
            File = entity.File,
            Hash = entity.Hash,
            Size = entity.Size,
            BuiltAt = entity.CreatedAt,
        };

    /// <summary>
    /// A row's snapshot, written once for a row already read and for a query, which then reads the
    /// snapshot's columns alone: a version of Habbo's keeps its whole file beside them.
    /// </summary>
    private sealed class Projection<TRow, TSnapshot>(Expression<Func<TRow, TSnapshot>> of)
    {
        public Expression<Func<TRow, TSnapshot>> Of { get; } = of;

        public Func<TRow, TSnapshot> Read { get; } = of.Compile();
    }
}
