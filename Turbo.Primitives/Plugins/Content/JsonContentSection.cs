using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// A content section whose items are one file, <c>content/&lt;name&gt;.json</c>: a JSON list of
/// <typeparamref name="TItem"/>. It reads and writes that file; the section says what an item's
/// key is, how one is made whole (<see cref="Normalize"/>) and how the hotel reads, saves and
/// removes its rows. A section whose items come with files beside the list (a chat style's
/// bitmaps) says so in <see cref="ReadFilesAsync"/>, <see cref="FilesOfAsync"/> and
/// <see cref="FileValueOf"/>.
/// <para>
/// An item's value is its JSON as <see cref="ValueOf"/> writes it: property names in camel case,
/// in the order <typeparamref name="TItem"/> declares them, nulls left out. The ledger keeps a
/// hash of it to tell a row staff changed from one still as the plugin gave it, so a field added
/// to <typeparamref name="TItem"/> later is left null while it has its default: the rows given
/// before it then still hash as they did.
/// </para>
/// </summary>
public abstract class JsonContentSection<TItem> : IContentSection
    where TItem : class
{
    /// <summary>The longest key the ledger keeps.</summary>
    public const int KEY_MAX_LENGTH = 255;

    private const string FILE_TYPE = ".json";

    /// <summary>
    /// How an item is written and read. A property the section does not know is an error, so a
    /// misspelt one is a fault rather than a default nobody chose.
    /// </summary>
    private static readonly JsonSerializerOptions JSON = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions FILE = new(JSON) { WriteIndented = true };

    private static readonly JsonDocumentOptions DOCUMENT = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public abstract string Name { get; }

    public abstract string Title { get; }

    public abstract int Order { get; }

    public abstract string InstallNode { get; }

    public abstract string ExportNode { get; }

    /// <summary>A row of a file follows its plugin.</summary>
    public bool Updates => true;

    /// <summary>A row stays when its item leaves the pack, unless the section says otherwise.</summary>
    public virtual bool Prunes => false;

    /// <summary>A file's rows are few enough to list, and each has its key.</summary>
    public bool Listed => true;

    /// <summary>The item's key in the section, read from a normalized item.</summary>
    protected abstract string KeyOf(TItem item);

    /// <summary>
    /// The item made whole: trimmed, and what a pack may leave out filled in with its default, so
    /// two items that mean the same have the same value. Throws
    /// <see cref="ArgumentException"/>, saying why, for one that names nothing a key can be read
    /// from; whether the hotel takes it is its editor's to say, as the item is written.
    /// </summary>
    protected abstract TItem Normalize(TItem item);

    public abstract Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    );

    public abstract Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    );

    public abstract Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    );

    /// <summary>The whole value: a section whose rows staff may move or place overrides it.</summary>
    public virtual string Compared(string value) => value;

    /// <summary>Never, unless the server gives rows of the section by itself.</summary>
    public virtual bool IsBuiltIn(ContentRow row) => false;

    /// <summary>Nothing, unless the section ends an install with something (a publish).</summary>
    public virtual Task InstalledAsync(
        ContentActor actor,
        PluginContentOptions options,
        CancellationToken ct
    ) => Task.CompletedTask;

    /// <summary>As the dry run answers: a section whose rows a later section's hold in place overrides it.</summary>
    public virtual Task<ImmutableArray<ContentWritten>> PlanRemovalAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        IReadOnlySet<string> leaving,
        CancellationToken ct
    ) => RemoveAsync(rows, actor, dryRun: true, ct);

    public ImmutableArray<string> Brings(ContentItem item) => [.. Brings(ItemOf(item.Value))];

    /// <summary>Nothing another section's items wait for: a section whose rows they name overrides it.</summary>
    protected virtual IEnumerable<string> Brings(TItem item) => [];

    /// <summary>
    /// The item with what its files in the pack say of it. A section whose items come with
    /// files reads each from <paramref name="folder"/>, the pack's <c>content/</c>, and puts
    /// what tells the file from another into the item, so a changed file is a changed item.
    /// Throws <see cref="ArgumentException"/> for a file that can't be the item's.
    /// </summary>
    protected virtual Task<TItem> ReadFilesAsync(TItem item, string folder, CancellationToken ct) =>
        Task.FromResult(item);

    /// <summary>
    /// The files the items of <paramref name="rows"/> come with, by their path in
    /// <c>content/</c>, as <see cref="ReadFilesAsync"/> finds them. None for a section whose
    /// items are the list alone.
    /// </summary>
    protected virtual Task<IReadOnlyDictionary<string, byte[]>> FilesOfAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    ) =>
        Task.FromResult<IReadOnlyDictionary<string, byte[]>>(
            ImmutableDictionary<string, byte[]>.Empty
        );

    /// <summary>
    /// A value as a pack's file holds it: without what <see cref="ReadFilesAsync"/> reads from
    /// the item's files, which a file that says it too could only contradict.
    /// </summary>
    protected virtual string FileValueOf(string value) => value;

    /// <summary>Nothing missing: a section whose items name other data overrides it.</summary>
    public virtual Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PluginContentOptions options,
        CancellationToken ct
    ) => Task.FromResult(ImmutableDictionary<string, ImmutableArray<string>>.Empty);

    public async Task<ContentPack> ReadPackAsync(string folder, CancellationToken ct)
    {
        var file = Name + FILE_TYPE;
        var path = Path.Combine(folder, file);

        if (!File.Exists(path))
            return ContentPack.Empty;

        JsonDocument document;

        try
        {
            var stream = File.OpenRead(path);

            await using (stream.ConfigureAwait(false))
                document = await JsonDocument
                    .ParseAsync(stream, DOCUMENT, ct)
                    .ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            return new ContentPack([], [new ContentFault(file, $"It is not JSON: {ex.Message}")]);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                return new ContentPack([], [new ContentFault(file, "It is not a list of items.")]);

            var items = ImmutableArray.CreateBuilder<ContentItem>();
            var faults = ImmutableArray.CreateBuilder<ContentFault>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var index = 0;

            foreach (var element in document.RootElement.EnumerateArray())
            {
                var place = $"item {++index}";

                try
                {
                    var item = await ReadFilesAsync(
                            Normalize(
                                element.Deserialize<TItem>(JSON)
                                    ?? throw new ArgumentException("It is null.")
                            ),
                            folder,
                            ct
                        )
                        .ConfigureAwait(false);
                    var key = KeyOf(item);

                    if (key.Length is 0 or > KEY_MAX_LENGTH)
                        faults.Add(
                            new ContentFault(place, $"Its key is 1 to {KEY_MAX_LENGTH} characters.")
                        );
                    else if (!seen.Add(key))
                        faults.Add(new ContentFault(key, "The file has it more than once."));
                    else
                        items.Add(new ContentItem(key, ValueOf(item)));
                }
                catch (Exception ex) when (ex is JsonException or ArgumentException)
                {
                    faults.Add(new ContentFault(place, ex.Message));
                }
            }

            return new ContentPack(items.ToImmutable(), faults.ToImmutable());
        }
    }

    public async Task<IReadOnlyDictionary<string, byte[]>> WritePackAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    ) =>
        new Dictionary<string, byte[]>(
            await FilesOfAsync(rows, ct).ConfigureAwait(false),
            StringComparer.Ordinal
        )
        {
            [Name + FILE_TYPE] = Encoding.UTF8.GetBytes(
                new JsonArray([
                    .. rows.Select(x => JsonNode.Parse(FileValueOf(x.Value))),
                ]).ToJsonString(FILE) + "\n"
            ),
        };

    /// <summary>An item's value: what the ledger hashes and a pack's file holds.</summary>
    protected static string ValueOf(TItem item) => JsonSerializer.Serialize(item, JSON);

    /// <summary>The item a value holds, as <see cref="ValueOf"/> wrote it.</summary>
    protected static TItem ItemOf(string value) =>
        JsonSerializer.Deserialize<TItem>(value, JSON)
        ?? throw new ArgumentException("The item is null.", nameof(value));

    /// <summary>One of the hotel's rows as a pack would hold it; <paramref name="item"/> is as the row is, whole.</summary>
    protected ContentRow RowOf(TItem item, int id) => new(KeyOf(item), TargetOf(id), ValueOf(item));

    /// <summary>
    /// Takes back the rows whose target is an id through <paramref name="take"/>, and answers
    /// every one of <paramref name="rows"/> in order: a row whose target is no id of this
    /// section holds nothing to take.
    /// </summary>
    protected static async Task<ImmutableArray<ContentWritten>> RemoveByIdAsync(
        ImmutableArray<ContentRow> rows,
        Func<IReadOnlyList<(string Key, int Id)>, Task<ImmutableArray<ContentWritten>>> take
    )
    {
        var taken = (
            await take([
                    .. rows.Select(x => (x.Key, Id: IdOf(x.TargetId)))
                        .Where(x => x.Id is not null)
                        .Select(x => (x.Key, x.Id!.Value)),
                ])
                .ConfigureAwait(false)
        ).ToDictionary(x => x.Key, StringComparer.Ordinal);

        return
        [
            .. rows.Select(row =>
                taken.GetValueOrDefault(row.Key) ?? ContentWritten.Done(row.Key, row.TargetId)
            ),
        ];
    }

    /// <summary>A row's id as the ledger keeps it.</summary>
    protected static string TargetOf(int id) =>
        id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The row id a target names; null for one that is no id of this section.</summary>
    protected static int? IdOf(string? targetId) =>
        int.TryParse(
            targetId,
            System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,
            out var id
        )
            ? id
            : null;
}
