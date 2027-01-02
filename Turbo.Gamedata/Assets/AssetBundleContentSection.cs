using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Assets;
using Turbo.Assets.Conversion;
using Turbo.Assets.Nitro;
using Turbo.Database.Entities.Assets;
using Turbo.Gamedata.Furniture;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// Asset bundles as pack content (<c>docs/packs.md</c>): the <c>.nitro</c> files a pack's
/// furniture, clothing, effects and pets are drawn from, and the room's own, each in the folder of
/// its kind (<c>content/bundles/furniture/&lt;name&gt;.nitro</c>) and keyed by that path without the
/// file type (<c>furniture/throne</c>). A pack's bundle is kept as an upload is, so a sync of
/// Habbo's libraries leaves it alone. Habbo's furni, clothing, effects and pets come with Habbo's
/// releases: a pack adds its own, and is never written over one of those. The room's libraries are
/// few and have the client's names, so the hotel's is kept until staff choose the pack's over it.
/// <para>
/// The hotel gives the parts of a clothing library and the effect of an effect library numbers of
/// its own, and renames the file to them. So such a bundle is known by what it holds beside its
/// numbers (<see cref="LibraryContent"/>), and a clothing bundle says which parts it draws, by the
/// numbers the pack's file has: that is what the pack's pieces name them by.
/// </para>
/// </summary>
internal sealed class AssetBundleContentSection(AssetBundleService bundles, IAssetBundleStore store)
    : FileContentSection
{
    private const string FILE_TYPE = ".nitro";
    private const string GONE = "The bundle it was is gone.";
    private const string PARTS_KEY = "parts";
    private const string HABBOS =
        "It is Habbo's furni: a pack adds furni and never replaces Habbo's.";
    private const string HABBOS_LIBRARY =
        "Habbo has a library of that name: a pack brings its own under another, and never replaces Habbo's.";

    /// <summary>The kinds a pack brings bundles of, by the folder each is in.</summary>
    private static readonly FrozenDictionary<string, AssetBundleKind> KINDS = new Dictionary<
        string,
        AssetBundleKind
    >(StringComparer.Ordinal)
    {
        [PackBundles.CLOTHING] = AssetBundleKind.Figure,
        [PackBundles.EFFECTS] = AssetBundleKind.Effect,
        ["furniture"] = AssetBundleKind.Furniture,
        [PackBundles.PETS] = AssetBundleKind.Pet,
        ["room"] = AssetBundleKind.Room,
        ["template"] = AssetBundleKind.Template,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<AssetBundleKind, string> FOLDERS =
        KINDS.ToFrozenDictionary(x => x.Value, x => x.Key);

    private static readonly string KIND_FOLDERS = string.Join(
        ", ",
        KINDS.Keys.Order(StringComparer.Ordinal)
    );

    public override string Name => PackBundles.SECTION;

    public override string Title => "Asset bundles";

    /// <summary>Before the clothing, the effects, the pets and the furniture drawn from them.</summary>
    public override int Order => 33;

    public override string InstallNode => PermissionNodes.Gamedata.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.GAMEDATA_VIEW;

    protected override (string? Key, string? Fault) KeyOf(string path)
    {
        var parts = path.Split(PackBundles.MARK);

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
            ? (PackBundles.KeyOf(parts[0], name), null)
            : (null, "Its name can't be a bundle's: use letters, digits, _, - and .");
    }

    protected override string? PathOf(string key) =>
        Named(key) is (var kind, var name)
            ? PackBundles.KeyOf(FOLDERS[kind], name) + FILE_TYPE
            : null;

    protected override string HashOf(byte[] data) => store.HashOf(data);

    protected override string ValueOf(string key, byte[] data)
    {
        var (kind, name) = Named(key)!.Value;

        return ValueOf(kind, name, data, null);
    }

    /// <summary>
    /// A bundle's value. One that does not read is known by its bytes: keeping it says what is
    /// wrong with it.
    /// </summary>
    /// <param name="fileNumbers">
    /// For a clothing library the hotel renamed, the number its file had for each part by the one
    /// it has now; null for a file as it came.
    /// </param>
    private string ValueOf(
        AssetBundleKind kind,
        string name,
        byte[] data,
        IReadOnlyDictionary<(string Type, int Number), int>? fileNumbers
    )
    {
        try
        {
            return kind switch
            {
                AssetBundleKind.Figure => ClothingValueOf(
                    name,
                    NitroBundle.Read(data),
                    fileNumbers
                ),
                AssetBundleKind.Effect => ValueOf(
                    LibraryContent.HashOfEffect(NitroBundle.Read(data), name)
                ),
                _ => ValueOf(HashOf(data)),
            };
        }
        catch (AssetFormatException)
        {
            return ValueOf(HashOf(data));
        }
    }

    private static string ClothingValueOf(
        string name,
        NitroBundle library,
        IReadOnlyDictionary<(string Type, int Number), int>? fileNumbers
    )
    {
        var parts = FigureLibraryParts
            .Read(library, name)
            .Select(x => (x.Type, fileNumbers?.GetValueOrDefault(x, x.Number) ?? x.Number))
            .Order();

        return new JsonObject
        {
            [HASH_KEY] = LibraryContent.HashOfFigure(library, name),
            [PARTS_KEY] = new JsonArray([.. parts.Select(x => (JsonNode)NameOf(x))]),
        }.ToJsonString();
    }

    /// <summary>What a clothing bundle's parts, an effect or a pet is to the items that wait for one.</summary>
    public override ImmutableArray<string> Brings(ContentItem item) =>
        Named(item.Key) switch
        {
            (AssetBundleKind.Figure, var name) =>
            [
                .. (JsonNode.Parse(item.Value)?[PARTS_KEY] as JsonArray ?? [])
                    .Select(x => PartOf(x!.GetValue<string>()))
                    .Select(x => ContentNames.ClothingPart(name, x.Type, x.Number)),
            ],
            (AssetBundleKind.Effect, var name) => [ContentNames.Effect(name)],
            (AssetBundleKind.Pet, var name) => [ContentNames.Pet(name)],
            _ => [],
        };

    private static string NameOf((string Type, int Number) part) =>
        string.Create(CultureInfo.InvariantCulture, $"{part.Type} {part.Number}");

    private static (string Type, int Number) PartOf(string name)
    {
        var mark = name.IndexOf(' ', StringComparison.Ordinal);

        return (name[..mark], int.Parse(name.AsSpan(mark + 1), CultureInfo.InvariantCulture));
    }

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    )
    {
        var held = await bundles
            .HeldAsync(
                [.. KINDS.Values],
                lookup is null
                    ? null
                    : [.. lookup.Keys.Select(Named).OfType<(AssetBundleKind, string)>()],
                lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                ct
            )
            .ConfigureAwait(false);
        var numbers = await FileNumbersAsync(held, ct).ConfigureAwait(false);
        var rows = ImmutableArray.CreateBuilder<ContentRow>(held.Count);

        foreach (var row in held)
            rows.Add(
                row.Kind is AssetBundleKind.Figure or AssetBundleKind.Effect
                && await ReadFileAsync(row, ct).ConfigureAwait(false) is { } data
                    ? new ContentRow(
                        KeyOf(row),
                        TargetOf(row.Id),
                        ValueOf(row.Kind, row.Name, data, numbers.GetValueOrDefault(row.Name))
                    )
                    : RowOf(KeyOf(row), row.Id, row.Hash)
            );

        return rows.MoveToImmutable();
    }

    private Task<Dictionary<string, Dictionary<(string Type, int Number), int>>> FileNumbersAsync(
        IEnumerable<AssetBundleEntity> rows,
        CancellationToken ct
    ) =>
        bundles.FileNumbersAsync(
            [.. rows.Where(x => x.Kind == AssetBundleKind.Figure).Select(x => x.Name)],
            ct
        );

    /// <summary>The file of a bundle the hotel has; null when it is gone.</summary>
    private async Task<byte[]?> ReadFileAsync(AssetBundleEntity row, CancellationToken ct)
    {
        var path = store.FullPathOf(row.Kind, row.Name);

        return row.Hash is not null && File.Exists(path)
            ? await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false)
            : null;
    }

    protected override async Task<ContentWritten> KeepAsync(
        ContentWrite write,
        byte[] data,
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var (kind, name) = Named(write.Key)!.Value;

        if ((await bundles.HabboLibrariesAsync([(kind, name)], ct).ConfigureAwait(false)).Count > 0)
            return ContentWritten.Refused(write.Key, HABBOS_LIBRARY);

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
        var held = await HeldAsync([.. rows.Select(x => IdOf(x.TargetId)).OfType<int>()], ct)
            .ConfigureAwait(false);
        var numbers = await FileNumbersAsync(held.Values, ct).ConfigureAwait(false);

        foreach (var row in held.Values)
            if (await ReadFileAsync(row, ct).ConfigureAwait(false) is { } data)
                files[KeyOf(row)] =
                    row.Kind == AssetBundleKind.Figure
                    && numbers.GetValueOrDefault(row.Name) is { } had
                        ? InFileNumbers(row.Name, data, had)
                        : data;

        return files;
    }

    /// <summary>A clothing library with its parts under the numbers its file had: those its pieces name them by in a pack.</summary>
    private static byte[] InFileNumbers(
        string name,
        byte[] data,
        Dictionary<(string Type, int Number), int> fileNumbers
    )
    {
        var moved = fileNumbers
            .Where(x => x.Key.Number != x.Value)
            .ToDictionary(x => x.Key, x => x.Value);

        return moved.Count == 0
            ? data
            : FigureLibraryParts.Renumber(NitroBundle.Read(data), name, moved).Write();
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
        PackBundles.KeyOf(FOLDERS[row.Kind], row.Name);

    /// <summary>The kind and name a key names; null for a key of no bundle a pack brings.</summary>
    private static (AssetBundleKind Kind, string Name)? Named(string key)
    {
        var mark = key.IndexOf(PackBundles.MARK, StringComparison.Ordinal);

        return mark > 0 && mark < key.Length - 1 && KINDS.TryGetValue(key[..mark], out var kind)
            ? (kind, key[(mark + 1)..])
            : null;
    }
}
