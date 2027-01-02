using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Database.Entities.Assets;
using Turbo.Gamedata.Furniture;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// Asset bundles as pack content (<c>docs/packs.md</c>): the <c>.nitro</c> files a pack's
/// furniture is drawn from, and the room's own, each in the folder of its kind
/// (<c>content/bundles/furniture/&lt;name&gt;.nitro</c>) and keyed by that path without the file
/// type (<c>furniture/throne</c>). A pack's bundle is kept as an upload is, so a sync of Habbo's
/// libraries leaves it alone. Habbo's furni come with Habbo's releases: a pack adds furni, and is
/// never written over one of those. The room's libraries are few and have the client's names, so
/// the hotel's is kept until staff choose the pack's over it.
/// </summary>
internal sealed class AssetBundleContentSection(AssetBundleService bundles, IAssetBundleStore store)
    : FileContentSection
{
    public const string NAME = "bundles";

    private const string FILE_TYPE = ".nitro";
    private const char KEY_MARK = '/';
    private const string GONE = "The bundle it was is gone.";
    private const string HABBOS =
        "It is Habbo's furni: a pack adds furni and never replaces Habbo's.";

    /// <summary>The kinds a pack brings bundles of, by the folder each is in.</summary>
    private static readonly FrozenDictionary<string, AssetBundleKind> KINDS = new Dictionary<
        string,
        AssetBundleKind
    >(StringComparer.Ordinal)
    {
        ["furniture"] = AssetBundleKind.Furniture,
        ["room"] = AssetBundleKind.Room,
        ["template"] = AssetBundleKind.Template,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<AssetBundleKind, string> FOLDERS =
        KINDS.ToFrozenDictionary(x => x.Value, x => x.Key);

    private static readonly string KIND_FOLDERS = string.Join(
        ", ",
        KINDS.Keys.Order(StringComparer.Ordinal)
    );

    public override string Name => NAME;

    public override string Title => "Asset bundles";

    /// <summary>Before the furniture drawn from them.</summary>
    public override int Order => 39;

    public override string InstallNode => PermissionNodes.Gamedata.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.GAMEDATA_VIEW;

    protected override (string? Key, string? Fault) KeyOf(string path)
    {
        var parts = path.Split(KEY_MARK);

        if (parts.Length != 2)
            return (null, $"A bundle lies in the folder of its kind: {KIND_FOLDERS}.");

        if (!KINDS.TryGetValue(parts[0], out var kind))
            return (null, $"A pack brings no bundles of that kind: {KIND_FOLDERS}.");

        if (
            !string.Equals(
                Path.GetExtension(parts[1]),
                FILE_TYPE,
                StringComparison.OrdinalIgnoreCase
            )
        )
            return (null, $"It is not a {FILE_TYPE} file.");

        var name = Path.GetFileNameWithoutExtension(parts[1]);

        return store.IsValidName(kind, name)
            ? ($"{parts[0]}{KEY_MARK}{name}", null)
            : (null, "Its name can't be a bundle's: use letters, digits, _, - and .");
    }

    protected override string? PathOf(string key) =>
        Named(key) is (var kind, var name) ? $"{FOLDERS[kind]}{KEY_MARK}{name}{FILE_TYPE}" : null;

    protected override string HashOf(byte[] data) => store.HashOf(data);

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        [
            .. (
                await bundles
                    .HeldAsync(
                        [.. KINDS.Values],
                        lookup is null
                            ? null
                            : [.. lookup.Keys.Select(Named).OfType<(AssetBundleKind, string)>()],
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
        var (kind, name) = Named(write.Key)!.Value;

        if (write.TargetId is not null)
        {
            var row = IdOf(write.TargetId) is { } id
                ? (await HeldAsync([id], ct).ConfigureAwait(false)).GetValueOrDefault(id)
                : null;

            if (row is null)
                return ContentWritten.Refused(write.Key, GONE);

            if (kind == AssetBundleKind.Furniture && row.Source != AssetBundleSource.Upload)
                return ContentWritten.Refused(write.Key, HABBOS);
        }

        if (bundles.PackBundleProblem(kind, name, data) is { } problem)
            return ContentWritten.Refused(write.Key, problem);

        return ContentWritten.Done(
            write.Key,
            batch.DryRun
                // A dry run has no id for a bundle it would add.
                ? write.TargetId ?? string.Empty
                : TargetOf(
                    await bundles
                        .KeepPackBundleAsync(kind, name, data, batch.Actor, ct)
                        .ConfigureAwait(false)
                )
        );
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
        {
            var path = store.FullPathOf(row.Kind, row.Name);

            if (row.Hash is not null && File.Exists(path))
                files[KeyOf(row)] = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
        }

        return files;
    }

    /// <summary>The bundles numbered <paramref name="ids"/> that the hotel has, by id.</summary>
    private async Task<Dictionary<int, AssetBundleEntity>> HeldAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken ct
    ) =>
        (
            await bundles.HeldAsync([.. KINDS.Values], null, ids, ct).ConfigureAwait(false)
        ).ToDictionary(x => x.Id);

    private static string KeyOf(AssetBundleEntity row) =>
        $"{FOLDERS[row.Kind]}{KEY_MARK}{row.Name}";

    /// <summary>The kind and name a key names; null for a key of no bundle a pack brings.</summary>
    private static (AssetBundleKind Kind, string Name)? Named(string key)
    {
        var mark = key.IndexOf(KEY_MARK, StringComparison.Ordinal);

        return mark > 0 && mark < key.Length - 1 && KINDS.TryGetValue(key[..mark], out var kind)
            ? (kind, key[(mark + 1)..])
            : null;
    }
}
