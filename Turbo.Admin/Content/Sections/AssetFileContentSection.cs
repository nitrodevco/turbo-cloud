using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Admin.Assets;
using Turbo.Database.Entities.Assets;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// Files of the asset folder as pack content (<c>docs/packs.md</c>): a folder of the pack laid out
/// as the asset folder's of its name is, so a file is where the client asks for it, and keyed by
/// its path there. One is kept through <see cref="AssetFiles"/>, as one staff import is, so the
/// next publish sends it. A file of Habbo's under the path is the hotel's until staff choose the
/// pack's over it, as any row of the hotel's is.
/// </summary>
internal abstract class AssetFileContentSection(AssetFiles files, IAssetBundleStore store)
    : FileContentSection
{
    private const string GONE = "The file it was is gone.";

    /// <summary>The kinds whose files are in the folder.</summary>
    protected abstract IReadOnlyList<AssetBundleKind> Kinds { get; }

    /// <summary>The kind that keeps the file at a path of the folder, and its name there.</summary>
    protected abstract (AssetBundleKind Kind, string Name) OwnerOf(string path);

    public override string InstallNode => PermissionNodes.Gamedata.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.GAMEDATA_VIEW;

    protected override (string? Key, string? Fault) KeyOf(string path)
    {
        var (kind, name) = OwnerOf(path);

        return store.IsValidName(kind, name)
            ? (path, null)
            : (null, "Its path can't be a file's: letters, digits, _ - and . only.");
    }

    protected override string? PathOf(string key) => KeyOf(key).Key;

    protected override string HashOf(byte[] data) => store.HashOf(data);

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        [
            .. (
                await files
                    .HeldAsync(
                        Kinds,
                        lookup is null ? null : [.. lookup.Keys.Select(OwnerOf)],
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            ).Select(x => RowOf(KeyOf(x), x.Id, x.Hash)),
        ];

    protected override async Task<ContentWritten> KeepAsync(
        ContentWrite write,
        byte[] data,
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var (kind, name) = OwnerOf(write.Key);

        if (
            write.TargetId is not null
            && (
                IdOf(write.TargetId) is not { } id
                || (await files.HeldAsync(Kinds, null, [id], ct).ConfigureAwait(false)).Count == 0
            )
        )
            return ContentWritten.Refused(write.Key, GONE);

        if (files.ProblemOf(kind, name, data) is { } problem)
            return ContentWritten.Refused(write.Key, problem);

        return ContentWritten.Done(
            write.Key,
            batch.DryRun
                // A dry run has no id for a file it would add.
                ? write.TargetId ?? string.Empty
                : TargetOf(
                    (
                        await files
                            .KeepAsync(kind, name, data, batch.Actor.Player, ct)
                            .ConfigureAwait(false)
                    ).Id
                )
        );
    }

    protected override async Task<IReadOnlyDictionary<string, byte[]>> FilesOfAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    )
    {
        var held = await files
            .HeldAsync(Kinds, null, [.. rows.Select(x => IdOf(x.TargetId)).OfType<int>()], ct)
            .ConfigureAwait(false);
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (var row in held)
        {
            var path = store.FullPathOf(row.Kind, row.Name);

            if (row.Hash is not null && File.Exists(path))
                found[KeyOf(row)] = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
        }

        return found;
    }

    /// <summary>A file's path in the folder, which the asset folder has under the same name.</summary>
    private string KeyOf(AssetBundleEntity row) =>
        store.PathOf(row.Kind, row.Name)[(Name.Length + 1)..];
}
