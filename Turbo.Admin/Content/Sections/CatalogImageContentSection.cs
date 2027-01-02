using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Admin.Catalog;
using Turbo.Database.Entities.Assets;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The catalog's pictures as pack content (<c>docs/packs.md</c>): the headers and teasers a
/// pack's pages show, each a file <c>content/catalog-images/&lt;name&gt;.gif</c>, keyed by the
/// name a page gives it. One is kept through <see cref="AdminCatalogImages"/>, as the Images
/// tab's upload keeps one, so the next publish sends it. A picture Habbo's sync brought is
/// Habbo's: a pack adds pictures, and is never written over one of those.
/// </summary>
internal sealed class CatalogImageContentSection(AdminCatalogImages images, IAssetBundleStore store)
    : FileContentSection
{
    public const string NAME = "catalog-images";

    private const string GONE = "The picture it was is gone.";
    private const string HABBOS =
        "It is Habbo's picture: a pack adds pictures and never replaces Habbo's.";

    public override string Name => NAME;

    public override string Title => "Catalog pictures";

    /// <summary>Before the pages that show them.</summary>
    public override int Order => 105;

    public override string InstallNode => PermissionNodes.Catalog.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.CATALOG_VIEW;

    protected override (string? Key, string? Fault) KeyOf(string path)
    {
        var name = AdminCatalogImages.NameOf(path);

        // The file a page's picture is loaded from is the one a pack holds it as.
        return name != path && AdminCatalogImages.FileOf(name) == path && store.IsValidName(path)
            ? (name, null)
            : (
                null,
                "A catalog picture is <name>.gif, the file the client asks for, whether it is a GIF or a PNG."
            );
    }

    protected override string? PathOf(string key) =>
        AdminCatalogImages.FileOf(key) is var file && KeyOf(file).Key == key ? file : null;

    protected override string HashOf(byte[] data) => store.HashOf(data);

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        [
            .. (
                await images
                    .HeldAsync(
                        lookup?.Keys,
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            ).Select(x => RowOf(AdminCatalogImages.NameOf(x.Name), x.Id, x.Hash)),
        ];

    protected override async Task<ContentWritten> KeepAsync(
        ContentWrite write,
        byte[] data,
        ContentBatch batch,
        CancellationToken ct
    )
    {
        if (write.TargetId is not null)
        {
            var row = IdOf(write.TargetId) is { } id
                ? (await HeldAsync([id], ct).ConfigureAwait(false)).GetValueOrDefault(id)
                : null;

            if (row is null)
                return ContentWritten.Refused(write.Key, GONE);

            if (row.Source != AssetBundleSource.Upload)
                return ContentWritten.Refused(write.Key, HABBOS);
        }

        if (images.ProblemOf(write.Key, data) is { } problem)
            return ContentWritten.Refused(write.Key, problem);

        // A dry run has no id for a picture it would add.
        if (batch.DryRun)
            return ContentWritten.Done(write.Key, write.TargetId ?? string.Empty);

        await images
            .UploadAsync(
                write.Key,
                AdminCatalogImages.FileOf(write.Key),
                data,
                batch.Actor.Player,
                ct
            )
            .ConfigureAwait(false);

        return (await images.HeldAsync([write.Key], null, ct).ConfigureAwait(false)) is [var kept]
            ? ContentWritten.Done(write.Key, TargetOf(kept.Id))
            : ContentWritten.Refused(write.Key, GONE);
    }

    protected override async Task<IReadOnlyDictionary<string, byte[]>> FilesOfAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    )
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (
            var row in (
                await HeldAsync([.. rows.Select(x => IdOf(x.TargetId)).OfType<int>()], ct)
                    .ConfigureAwait(false)
            ).Values
        )
            if (
                row.Hash is not null
                && images.FilePathOf(AdminCatalogImages.NameOf(row.Name)) is { } path
            )
                files[AdminCatalogImages.NameOf(row.Name)] = await File.ReadAllBytesAsync(path, ct)
                    .ConfigureAwait(false);

        return files;
    }

    /// <summary>The pictures numbered <paramref name="ids"/> that the hotel has a record of, by id.</summary>
    private async Task<Dictionary<int, AssetBundleEntity>> HeldAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken ct
    ) => (await images.HeldAsync(null, ids, ct).ConfigureAwait(false)).ToDictionary(x => x.Id);
}
