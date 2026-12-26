using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Turbo.Assets;
using Turbo.Assets.Nitro;
using Turbo.Gamedata.Habbo.Client;
using Turbo.Habbo.Client;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Gamedata.Assets.Publishing;

/// <summary>
/// What changed from an older copy of a file to a newer one: from the copy a publish target holds to
/// the hotel's, and from the hotel's window templates to what Habbo's release would build
/// (<see cref="ClientBundleBuilder.CompareTemplatesAsync"/>). A bundle is compared file by file (a
/// zip's entries): its window templates (<c>templates.json</c>) by template, its texts
/// (<c>DefaultLocalizations_&lt;language&gt;.json</c>) by key, and every other file (the images, the
/// asset data) by its bytes. The client build stamp a JSON file is packed with
/// (<c>"version":"99_classic-js-69df354f4175"</c>) is set aside: a bundle that differs only in it
/// changes nothing for players.
/// </summary>
internal static partial class BundleComparer
{
    /// <summary>The other files a comparison lists; it counts them all.</summary>
    public const int MAX_ENTRIES = 300;

    /// <summary>The text keys a language's difference lists; it counts them all.</summary>
    public const int MAX_TEXT_EDITS = 200;

    /// <summary>
    /// The most one file in a bundle may unpack to, to be compared: the target's copy is read from
    /// outside the hotel, and a zip says what it unpacks to without having to be true.
    /// </summary>
    public const long MAX_ENTRY_BYTES = 32L * 1024 * 1024;

    /// <summary>The most all the files in a bundle may unpack to, to be compared.</summary>
    public const long MAX_BUNDLE_BYTES = 128L * 1024 * 1024;

    private const int READ_CHUNK = 81920;

    private const string TEXTS_PREFIX = "DefaultLocalizations_";
    private const string TEXTS_SUFFIX = ".json";
    private const string STAMP_PROPERTY = "version";

    private static readonly byte[] PNG = [0x89, (byte)'P', (byte)'N', (byte)'G'];

    [GeneratedRegex(@"^\d+_classic-js-[0-9a-f]+$")]
    private static partial Regex Stamp();

    [GeneratedRegex(@"\$\{([^${}]+)\}")]
    private static partial Regex TextKey();

    /// <summary>What a comparison found, for <see cref="AssetPublishComparison"/> and <see cref="HabboClientTemplateComparison"/>.</summary>
    public sealed record Found(
        AssetCompareResult Result,
        string? StampBefore = null,
        string? StampAfter = null,
        ImmutableArray<AssetWindowDiff> Windows = default,
        ImmutableArray<AssetTextDiff> Texts = default,
        ImmutableArray<AssetEntryDiff> Entries = default,
        int EntriesChanged = 0,
        string? Problem = null
    );

    /// <summary>
    /// Compares the target's copy (<paramref name="before"/>) with the hotel's; <paramref name="name"/>
    /// is the file's name, which says, when it is not a <paramref name="bundle"/>, whether it is an image.
    /// </summary>
    public static Found Compare(
        string name,
        byte[] before,
        byte[] after,
        bool bundle,
        long maxEntryBytes = MAX_ENTRY_BYTES,
        long maxBundleBytes = MAX_BUNDLE_BYTES
    )
    {
        if (!bundle)
            return before.AsSpan().SequenceEqual(after)
                ? new Found(AssetCompareResult.Same)
                : new Found(
                    AssetCompareResult.Changed,
                    Entries: [EntryOf(name, before, after)],
                    EntriesChanged: 1
                );

        IReadOnlyDictionary<string, byte[]> old;
        IReadOnlyDictionary<string, byte[]> now;

        try
        {
            old = Read(before, maxEntryBytes, maxBundleBytes);
        }
        catch (AssetFormatException ex)
        {
            return new Found(
                AssetCompareResult.Unreadable,
                Problem: $"The target's copy is not a bundle it can read: {ex.Message}"
            );
        }

        try
        {
            now = Read(after, maxEntryBytes, maxBundleBytes);
        }
        catch (AssetFormatException ex)
        {
            return new Found(
                AssetCompareResult.Unreadable,
                Problem: $"The hotel's copy is not a bundle it can read: {ex.Message}"
            );
        }

        return CompareFiles(old, now);
    }

    /// <summary>Compares a bundle's files, by name, with those of a newer copy of it; a side with none has no such bundle.</summary>
    public static Found CompareFiles(
        IReadOnlyDictionary<string, byte[]> old,
        IReadOnlyDictionary<string, byte[]> now
    )
    {
        string? stampBefore = null;
        string? stampAfter = null;
        var windows = new List<AssetWindowDiff>();
        var texts = new List<AssetTextDiff>();
        var entries = new List<AssetEntryDiff>();

        foreach (var file in old.Keys.Union(now.Keys).Order(StringComparer.Ordinal))
        {
            var was = old.GetValueOrDefault(file);
            var @is = now.GetValueOrDefault(file);
            var same = was is not null && @is is not null && was.AsSpan().SequenceEqual(@is);

            // The templates carry the stamp, so they are read even when they are the same.
            if (same && file != ClientTemplates.TEMPLATES_FILE)
                continue;

            var json = file.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            var oldJson = json ? Unstamped(was, ref stampBefore) : null;
            var newJson = json ? Unstamped(@is, ref stampAfter) : null;

            if (same)
                continue;

            if (
                json
                && (was is null || oldJson is not null)
                && (@is is null || newJson is not null)
            )
            {
                if (JsonNode.DeepEquals(oldJson, newJson))
                    continue;

                if (file == ClientTemplates.TEMPLATES_FILE)
                {
                    windows.AddRange(WindowsOf(oldJson as JsonObject, newJson as JsonObject));

                    continue;
                }

                if (LanguageOf(file) is { } language)
                {
                    if (TextsOf(language, oldJson as JsonObject, newJson as JsonObject) is { } diff)
                        texts.Add(diff);

                    continue;
                }
            }

            entries.Add(EntryOf(file, was, @is));
        }

        var result =
            windows.Count > 0 || texts.Count > 0 || entries.Count > 0 ? AssetCompareResult.Changed
            : stampBefore != stampAfter ? AssetCompareResult.StampOnly
            : AssetCompareResult.Same;

        return new Found(
            result,
            stampBefore,
            stampAfter,
            [.. windows],
            [.. texts],
            [.. entries.Take(MAX_ENTRIES)],
            entries.Count
        );
    }

    /// <summary>
    /// A bundle's files, each unpacked only up to <paramref name="maxEntryBytes"/> and all of them up
    /// to <paramref name="maxBundleBytes"/>, however much the zip says they hold: past either it is
    /// refused (<see cref="AssetFormatException"/>, saying which), before more is unpacked.
    /// </summary>
    public static IReadOnlyDictionary<string, byte[]> Read(
        byte[] data,
        long maxEntryBytes = MAX_ENTRY_BYTES,
        long maxBundleBytes = MAX_BUNDLE_BYTES
    )
    {
        if (!NitroBundle.IsNitro(data))
            throw new AssetFormatException("Not a .nitro bundle: the file is not a zip.");

        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var buffer = new byte[READ_CHUNK];
        long total = 0;

        try
        {
            using var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);

            foreach (var entry in zip.Entries.Where(x => !x.FullName.EndsWith('/')))
            {
                if (entry.Length > maxEntryBytes)
                    throw TooLarge(entry.FullName, maxEntryBytes);

                using var stream = entry.Open();
                using var output = new MemoryStream();
                int read;

                while ((read = stream.Read(buffer)) > 0)
                {
                    if (output.Length + read > maxEntryBytes)
                        throw TooLarge(entry.FullName, maxEntryBytes);

                    if ((total += read) > maxBundleBytes)
                        throw new AssetFormatException(
                            $"Its files unpack to more than the {Megabytes(maxBundleBytes)} compared."
                        );

                    output.Write(buffer, 0, read);
                }

                files[entry.FullName] = output.ToArray();
            }
        }
        catch (InvalidDataException ex)
        {
            throw new AssetFormatException("The .nitro bundle is not a readable zip.", ex);
        }

        return files;
    }

    private static AssetFormatException TooLarge(string entry, long max) =>
        new($"{entry} unpacks to more than the {Megabytes(max)} compared.");

    private static string Megabytes(long bytes) =>
        bytes >= 1024 * 1024 ? $"{bytes / (1024 * 1024)} MB" : $"{bytes} bytes";

    /// <summary>Whether a file is one a comparison can show: a PNG or a GIF.</summary>
    public static bool IsImage(string name) =>
        name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The JSON file without the build stamp it was packed with, which is kept in
    /// <paramref name="stamp"/> (the first one found); null when it is missing or not JSON.
    /// </summary>
    private static JsonNode? Unstamped(byte[]? data, ref string? stamp)
    {
        if (data is null)
            return null;

        JsonNode? node;

        try
        {
            node = JsonNode.Parse(data);
        }
        catch (JsonException)
        {
            return null;
        }

        if (
            node is JsonObject root
            && root[STAMP_PROPERTY] is JsonValue value
            && value.TryGetValue<string>(out var text)
            && Stamp().IsMatch(text)
        )
        {
            root.Remove(STAMP_PROPERTY);
            stamp ??= text;
        }

        return node;
    }

    private static string? LanguageOf(string file) =>
        file.StartsWith(TEXTS_PREFIX, StringComparison.Ordinal)
        && file.EndsWith(TEXTS_SUFFIX, StringComparison.Ordinal)
        && file.Length > TEXTS_PREFIX.Length + TEXTS_SUFFIX.Length
            ? file[TEXTS_PREFIX.Length..^TEXTS_SUFFIX.Length]
            : null;

    private static IEnumerable<AssetWindowDiff> WindowsOf(JsonObject? before, JsonObject? after)
    {
        var old = before?["templates"] as JsonObject;
        var now = after?["templates"] as JsonObject;
        var ids = (old?.Select(x => x.Key) ?? [])
            .Union(now?.Select(x => x.Key) ?? [])
            .Order(StringComparer.Ordinal);

        foreach (var id in ids)
        {
            var was = old?[id] as JsonObject;
            var @is = now?[id] as JsonObject;

            if (was is null)
                yield return new AssetWindowDiff(id, AssetDiffChange.Added, [], [], [], [], [], []);
            else if (@is is null)
                yield return new AssetWindowDiff(
                    id,
                    AssetDiffChange.Removed,
                    [],
                    [],
                    [],
                    [],
                    [],
                    []
                );
            else if (!JsonNode.DeepEquals(was, @is))
                yield return ChangedWindow(id, was, @is);
        }
    }

    private static AssetWindowDiff ChangedWindow(string id, JsonObject was, JsonObject @is)
    {
        var old = ElementsOf(was).ToLookup(x => x.Label, x => x.Own, StringComparer.Ordinal);
        var now = ElementsOf(@is).ToLookup(x => x.Label, x => x.Own, StringComparer.Ordinal);
        var added = new List<string>();
        var removed = new List<string>();
        var changed = new List<AssetElementDiff>();

        foreach (
            var label in old.Select(x => x.Key)
                .Union(now.Select(x => x.Key))
                .Order(StringComparer.Ordinal)
        )
        {
            var gone = old[label].ToList();
            var come = now[label].ToList();

            // Several elements may go by one label: those alike on both sides are no change, and
            // what is left is paired in the window's order.
            for (var i = gone.Count - 1; i >= 0; i--)
            {
                var alike = come.FindIndex(x => JsonNode.DeepEquals(x, gone[i]));

                if (alike < 0)
                    continue;

                gone.RemoveAt(i);
                come.RemoveAt(alike);
            }

            var both = Math.Min(gone.Count, come.Count);

            for (var i = 0; i < both; i++)
                changed.Add(
                    new AssetElementDiff(
                        label,
                        EditsOf(PropertiesOf("", gone[i]), PropertiesOf("", come[i]))
                    )
                );

            removed.AddRange(gone.Skip(both).Select(_ => label));
            added.AddRange(come.Skip(both).Select(_ => label));
        }

        var oldKeys = TextKeysOf(was);
        var newKeys = TextKeysOf(@is);

        return new AssetWindowDiff(
            id,
            AssetDiffChange.Changed,
            [.. added],
            [.. removed],
            [.. newKeys.Except(oldKeys).Order(StringComparer.Ordinal)],
            [.. oldKeys.Except(newKeys).Order(StringComparer.Ordinal)],
            [.. changed],
            EditsOf(
                LayoutsOf(was).SelectMany(x => PropertiesOf(x.Prefix, x.Layout)),
                LayoutsOf(@is).SelectMany(x => PropertiesOf(x.Prefix, x.Layout))
            )
        );
    }

    /// <summary>
    /// A template, and the window layouts it carries (<c>skins</c>), each a template of its own whose
    /// elements and properties go by its key: <c>scrollable_itemlist_vertical:0/</c>.
    /// </summary>
    private static IEnumerable<(string Prefix, JsonObject Layout)> LayoutsOf(JsonObject template)
    {
        yield return ("", template);

        foreach (var (key, skin) in template["skins"] as JsonObject ?? [])
            if (skin is JsonObject layout)
                yield return ($"{key}/", layout);
    }

    /// <summary>
    /// A template's elements at any depth, in order, each as its JSON without its children and
    /// labelled as <see cref="AssetElementDiff.Element"/> says.
    /// </summary>
    private static List<(string Label, JsonObject Own)> ElementsOf(JsonObject template)
    {
        var found = new List<(string Label, JsonObject Own)>();

        foreach (var (prefix, layout) in LayoutsOf(template))
        {
            Walk(layout["elements"] as JsonArray, prefix);

            void Walk(JsonArray? elements, string above)
            {
                foreach (var element in elements?.OfType<JsonObject>() ?? [])
                {
                    var name = TextOf(element["name"]);
                    var own = (JsonObject)element.DeepClone();

                    own.Remove("children");
                    found.Add((name is null ? above + TextOf(element["tag"]) : prefix + name, own));
                    Walk(
                        element["children"] as JsonArray,
                        name is null ? above : $"{prefix}{name}/"
                    );
                }
            }
        }

        return found;
    }

    /// <summary>
    /// The properties of an element or a template but the parts compared by themselves, those of a
    /// property that is an object each on its own (<c>params.scale</c>).
    /// </summary>
    private static IEnumerable<(string Property, JsonNode? Value)> PropertiesOf(
        string prefix,
        JsonObject node
    )
    {
        foreach (var (property, value) in node)
        {
            if (property is "elements" or "skins")
                continue;

            if (value is JsonObject nested)
                foreach (var (inner, innerValue) in nested)
                    yield return ($"{prefix}{property}.{inner}", innerValue);
            else
                yield return ($"{prefix}{property}", value);
        }
    }

    private static ImmutableArray<AssetPropertyEdit> EditsOf(
        IEnumerable<(string Property, JsonNode? Value)> before,
        IEnumerable<(string Property, JsonNode? Value)> after
    )
    {
        var old = before.ToDictionary(x => x.Property, x => x.Value, StringComparer.Ordinal);
        var now = after.ToDictionary(x => x.Property, x => x.Value, StringComparer.Ordinal);

        return
        [
            .. old
                .Keys.Union(now.Keys)
                .Where(x =>
                    !JsonNode.DeepEquals(old.GetValueOrDefault(x), now.GetValueOrDefault(x))
                )
                .Order(StringComparer.Ordinal)
                .Select(x => new AssetPropertyEdit(
                    x,
                    TextOf(old.GetValueOrDefault(x)),
                    TextOf(now.GetValueOrDefault(x))
                )),
        ];
    }

    /// <summary>The text keys a template's strings name (<c>${catalog.title}</c> names <c>catalog.title</c>).</summary>
    private static HashSet<string> TextKeysOf(JsonNode template)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<JsonNode?>([template]);

        while (stack.TryPop(out var node))
        {
            switch (node)
            {
                case JsonObject obj:
                    foreach (var (_, child) in obj)
                        stack.Push(child);

                    break;
                case JsonArray array:
                    foreach (var child in array)
                        stack.Push(child);

                    break;
                case JsonValue value when value.TryGetValue<string>(out var text):
                    foreach (Match match in TextKey().Matches(text))
                        keys.Add(match.Groups[1].Value);

                    break;
            }
        }

        return keys;
    }

    private static AssetTextDiff? TextsOf(string language, JsonObject? before, JsonObject? after)
    {
        var old = before ?? [];
        var now = after ?? [];
        var edits = new List<AssetTextEdit>();

        foreach (var key in old.Select(x => x.Key).Union(now.Select(x => x.Key)))
        {
            var was = TextOf(old[key]);
            var @is = TextOf(now[key]);

            if (!old.ContainsKey(key))
                edits.Add(new AssetTextEdit(key, AssetDiffChange.Added, null, @is));
            else if (!now.ContainsKey(key))
                edits.Add(new AssetTextEdit(key, AssetDiffChange.Removed, was, null));
            else if (was != @is)
                edits.Add(new AssetTextEdit(key, AssetDiffChange.Changed, was, @is));
        }

        if (edits.Count == 0)
            return null;

        return new AssetTextDiff(
            language,
            edits.Count(x => x.Change == AssetDiffChange.Added),
            edits.Count(x => x.Change == AssetDiffChange.Removed),
            edits.Count(x => x.Change == AssetDiffChange.Changed),
            [
                .. edits
                    .OrderBy(x => x.Change)
                    .ThenBy(x => x.Key, StringComparer.Ordinal)
                    .Take(MAX_TEXT_EDITS),
            ]
        );
    }

    private static string? TextOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : node?.ToJsonString();

    private static AssetEntryDiff EntryOf(string name, byte[]? before, byte[]? after) =>
        new(
            name,
            before is null ? AssetDiffChange.Added
                : after is null ? AssetDiffChange.Removed
                : AssetDiffChange.Changed,
            before?.LongLength,
            after?.LongLength,
            before is null ? null : PixelsOf(before),
            after is null ? null : PixelsOf(after)
        );

    /// <summary>A PNG's or a GIF's width and height, from its header; null for anything else.</summary>
    private static AssetPixelSize? PixelsOf(byte[] data)
    {
        if (data.Length >= 24 && data.AsSpan(0, 4).SequenceEqual(PNG))
            return new AssetPixelSize(
                BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16)),
                BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20))
            );

        if (data.Length >= 10 && data[0] == 'G' && data[1] == 'I' && data[2] == 'F')
            return new AssetPixelSize(
                BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6)),
                BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8))
            );

        return null;
    }
}
