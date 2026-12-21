using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// A content section whose items are files alone (<c>docs/packs.md</c>): the files in the folder
/// named after the section (<c>content/bundles/</c>), with no list. An item's key is its file's
/// path as the section reads it, and its value the file's hash, which is all the ledger keeps
/// of a file. The hotel's row is the record it keeps of the file it took, with the hash it has
/// of it, so a file the hotel keeps as the pack has it reads back equal. A derived section says
/// which files are items, reads the hotel's rows, and keeps and removes one.
/// </summary>
public abstract class FileContentSection : IContentSection
{
    private const char PATH_MARK = '/';
    private const string HASH_KEY = "hash";

    public abstract string Name { get; }

    public abstract string Title { get; }

    public abstract int Order { get; }

    public abstract string InstallNode { get; }

    public abstract string ExportNode { get; }

    /// <summary>A file follows its plugin: a changed file is a changed item.</summary>
    public bool Updates => true;

    /// <summary>A row stays when its item leaves the pack, unless the section says otherwise.</summary>
    public virtual bool Prunes => false;

    public bool Listed => true;

    /// <summary>
    /// The key the file at <paramref name="path"/> is an item under, or why it is none.
    /// <paramref name="path"/> is from the section's folder, its folders joined by <c>/</c>.
    /// </summary>
    protected abstract (string? Key, string? Fault) KeyOf(string path);

    /// <summary>The path from the section's folder of the file an item is; null for a key of no file.</summary>
    protected abstract string? PathOf(string key);

    /// <summary>The hash the hotel keeps of a file it takes, so a row reads back as its pack's item.</summary>
    protected abstract string HashOf(byte[] data);

    /// <summary>
    /// Keeps <paramref name="data"/>, the file of <paramref name="write"/>, as the hotel's, over
    /// the row the write names when it names one, and answers the row it is or why it was
    /// refused. On the batch's dry run everything is checked and nothing kept.
    /// </summary>
    protected abstract Task<ContentWritten> KeepAsync(
        ContentWrite write,
        byte[] data,
        ContentBatch batch,
        CancellationToken ct
    );

    /// <summary>The file of each of <paramref name="rows"/> the hotel still has, by the row's key.</summary>
    protected abstract Task<IReadOnlyDictionary<string, byte[]>> FilesOfAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    );

    public abstract Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    );

    public abstract Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    );

    /// <summary>As the dry run answers: a section whose files a later section's rows hold in place overrides it.</summary>
    public virtual Task<ImmutableArray<ContentWritten>> PlanRemovalAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        IReadOnlySet<string> leaving,
        CancellationToken ct
    ) => RemoveAsync(rows, actor, dryRun: true, ct);

    /// <summary>A file names nothing another section's items wait for.</summary>
    public ImmutableArray<string> Brings(ContentItem item) => [];

    /// <summary>A file needs nothing of the hotel.</summary>
    public Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PluginContentOptions options,
        CancellationToken ct
    ) => Task.FromResult(ImmutableDictionary<string, ImmutableArray<string>>.Empty);

    public async Task<ContentPack> ReadPackAsync(string folder, CancellationToken ct)
    {
        var root = Path.Combine(folder, Name);

        if (!Directory.Exists(root))
            return ContentPack.Empty;

        var items = ImmutableArray.CreateBuilder<ContentItem>();
        var faults = ImmutableArray.CreateBuilder<ContentFault>();
        var keys = new HashSet<string>(StringComparer.Ordinal);

        foreach (
            var path in Directory
                .EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Select(x => Path.GetRelativePath(root, x).Replace('\\', PATH_MARK))
                .Order(StringComparer.Ordinal)
        )
        {
            var (key, fault) = KeyOf(path);

            if (key is null)
                faults.Add(new ContentFault(path, fault ?? "It is no file of the section."));
            else if (key.Length is 0 or > JsonContentSection<object>.KEY_MAX_LENGTH)
                faults.Add(
                    new ContentFault(
                        path,
                        $"Its key is 1 to {JsonContentSection<object>.KEY_MAX_LENGTH} characters."
                    )
                );
            else if (!keys.Add(key))
                faults.Add(new ContentFault(path, $"The pack has {key} twice."));
            else
                items.Add(
                    new ContentItem(
                        key,
                        ValueOf(
                            HashOf(
                                await File.ReadAllBytesAsync(Path.Combine(root, FullOf(path)), ct)
                                    .ConfigureAwait(false)
                            )
                        )
                    )
                );
        }

        return new ContentPack(items.ToImmutable(), faults.ToImmutable());
    }

    public async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var answers = ImmutableArray.CreateBuilder<ContentWritten>(batch.Items.Length);

        foreach (var write in batch.Items)
        {
            if (PathOf(write.Key) is not { } path)
            {
                answers.Add(ContentWritten.Refused(write.Key, "It names no file of the section."));
                continue;
            }

            var file = Path.Combine(batch.Folder, Name, FullOf(path));

            if (!File.Exists(file))
            {
                answers.Add(ContentWritten.Refused(write.Key, "The pack no longer has it."));
                continue;
            }

            var data = await File.ReadAllBytesAsync(file, ct).ConfigureAwait(false);

            // The ledger records the hash the item was read with: a file swapped since is not it.
            answers.Add(
                HashOf(data) == HashIn(write.Value)
                    ? await KeepAsync(write, data, batch, ct).ConfigureAwait(false)
                    : ContentWritten.Refused(
                        write.Key,
                        "The pack's file changed while it was being installed."
                    )
            );
        }

        return answers.MoveToImmutable();
    }

    public async Task<IReadOnlyDictionary<string, byte[]>> WritePackAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    )
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (var (key, data) in await FilesOfAsync(rows, ct).ConfigureAwait(false))
            if (PathOf(key) is { } path)
                files[$"{Name}{PATH_MARK}{path}"] = data;

        return files;
    }

    /// <summary>One of the hotel's files as a pack would hold it: under its key, with the hash the hotel keeps of it.</summary>
    protected static ContentRow RowOf(string key, int id, string? hash) =>
        new(key, TargetOf(id), ValueOf(hash));

    /// <summary>A row's id as the ledger keeps it.</summary>
    protected static string TargetOf(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>The row id a target names; null for one that is no id of this section.</summary>
    protected static int? IdOf(string? targetId) =>
        int.TryParse(targetId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;

    /// <summary>An item's value: its file's hash, null for a row whose file the hotel has not.</summary>
    private static string ValueOf(string? hash) =>
        new JsonObject { [HASH_KEY] = hash }.ToJsonString();

    private static string? HashIn(string value) =>
        JsonNode.Parse(value)?[HASH_KEY]?.GetValue<string>();

    /// <summary>A path of the section as this machine writes one.</summary>
    private static string FullOf(string path) =>
        path.Replace(PATH_MARK, Path.DirectorySeparatorChar);
}
