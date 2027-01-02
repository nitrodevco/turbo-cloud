using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// Pieces of clothing as pack content (<c>content/clothing.json</c>, <c>docs/packs.md</c>): each
/// by a name of its own, drawn from the pack's bundles, the hotel's or Habbo's. The hotel gives a
/// piece its number, and keeps it as the pack's piece changes, so what players saved stays as it
/// is. Habbo's pieces come with Habbo's releases: a pack adds its own.
/// </summary>
internal sealed class ClothingContentSection(GamedataClothingService clothing)
    : JsonContentSection<ClothingContentItem>,
        IPruningContentSection
{
    public const string NAME = ContentSections.CLOTHING;

    private const string WORN = "Players may be wearing it.";

    public override string Name => NAME;

    public override string Title => "Clothing";

    /// <summary>After the bundles they are drawn from, before everything that names a piece.</summary>
    public override int Order => 34;

    public override string InstallNode => PermissionNodes.Gamedata.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.GAMEDATA_VIEW;

    protected override string KeyOf(ClothingContentItem item) => item.Key!;

    protected override ClothingContentItem Normalize(ClothingContentItem item) =>
        ClothingContentItems.Normalize(item);

    protected override IEnumerable<string> Brings(ClothingContentItem item) =>
        [ContentNames.ClothingPiece(item.Key!)];

    /// <summary>The bundles that draw its parts; Habbo's parts come with Habbo's releases.</summary>
    protected override IEnumerable<ContentUse> Uses(ClothingContentItem item) =>
        (item.Parts ?? [])
            .Select(x => x.Bundle)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Select(x => ContentUse.Bundle(PackBundles.CLOTHING, x));

    public override Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PackInstallOptions options,
        CancellationToken ct
    ) => clothing.MissingPartsAsync([.. items.Select(x => ItemOf(x.Value))], ct);

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        [
            .. (
                await clothing
                    .HeldPiecesAsync(
                        lookup?.Keys,
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            ).Select(x => RowOf(x.Item, x.Id)),
        ];

    public override Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    ) =>
        clothing.GivePiecesAsync(
            [.. batch.Items.Select(x => (x.Key, IdOf(x.TargetId), ItemOf(x.Value)))],
            batch,
            ct
        );

    /// <summary>A player may have one on, or saved in a look.</summary>
    public string? WhyRowsStay => WORN;

    public Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) =>
        Task.FromResult<ImmutableArray<ContentWritten>>([
            .. rows.Select(x => ContentWritten.Refused(x.Key, WORN)),
        ]);
}
