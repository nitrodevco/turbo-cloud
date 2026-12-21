using System.Collections.Immutable;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Tests.Support;

/// <summary>
/// A content section over a list in memory, for tests of what the plugin system does with any
/// section: notes by name. It behaves as a hotel's editor would where a test needs it to: a note
/// whose text is <see cref="REFUSED"/> is refused, one that needs something <see cref="Has"/>
/// lacks is missing it, and one whose text starts with <see cref="HELD"/> is not taken back.
/// It prunes only when a test sets <see cref="Pruning"/>.
/// A note brings its own name: what a note of a later section may need.
/// </summary>
internal sealed class NotesContentSection(
    string name = "notes",
    string title = "Notes",
    int order = 1
) : JsonContentSection<NoteContentItem>
{
    /// <summary>
    /// The nodes of the hotel's own content sections: the panel resolves only nodes the hotel
    /// registers, so one made up here would be held by nobody.
    /// </summary>
    public const string INSTALL_NODE = PermissionNodes.Content.MANAGE;
    public const string EXPORT_NODE = PermissionNodes.Admin.CONTENT_VIEW;
    public const string REFUSED = "refuse me";
    public const string HELD = "held";

    private int _nextId = 1;

    /// <summary>The hotel's notes, by id.</summary>
    public Dictionary<int, NoteContentItem> Rows { get; } = [];

    /// <summary>What a note may need that the hotel has.</summary>
    public HashSet<string> Has { get; } = new(StringComparer.Ordinal);

    /// <summary>How the hotel stores a note's text: as it came, unless a test says otherwise.</summary>
    public Func<string, string> Stores { get; set; } = text => text;

    /// <summary>What a write throws, for a section whose editor fails.</summary>
    public Exception? Fails { get; set; }

    /// <summary>The batches written for real, dry runs left out.</summary>
    public int Writes { get; private set; }

    /// <summary>How the content was last asked for: the options of the install that ran it.</summary>
    public PluginContentOptions? Asked { get; private set; }

    /// <summary>What a real write does first: a write that itself changes what the hotel has.</summary>
    public Func<Task>? Writing { get; set; }

    public override string Name => name;

    public override string Title => title;

    public override int Order => order;

    public override string InstallNode => INSTALL_NODE;

    public override string ExportNode => EXPORT_NODE;

    /// <summary>Whether an install may delete the notes its pack no longer has; a test says so.</summary>
    public bool Pruning { get; set; }

    public override bool Prunes => Pruning;

    /// <summary>A note staff made, or what they changed one to; answers its id.</summary>
    public int Put(string note, string text)
    {
        var id = Rows.FirstOrDefault(x => x.Value.Name == note).Key is > 0 and var known
            ? known
            : _nextId++;

        Rows[id] = new NoteContentItem(note, text, null);

        return id;
    }

    /// <summary>The text of the hotel's note of that name; null when it has none.</summary>
    public string? TextOf(string note) => Rows.Values.FirstOrDefault(x => x.Name == note)?.Text;

    public void Remove(string note) => Rows.Remove(Rows.First(x => x.Value.Name == note).Key);

    protected override string KeyOf(NoteContentItem item) => item.Name!;

    protected override NoteContentItem Normalize(NoteContentItem item) =>
        new(
            (item.Name ?? string.Empty).Trim() is { Length: > 0 } known
                ? known
                : throw new ArgumentException("It has no name."),
            item.Text ?? string.Empty,
            item.Needs
        );

    protected override IEnumerable<string> Brings(NoteContentItem item) => [item.Name!];

    public override Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        Task.FromResult<ImmutableArray<ContentRow>>([
            .. Rows.OrderBy(x => x.Key)
                .Where(x =>
                    lookup is null
                    || lookup.Keys.Contains(x.Value.Name!, StringComparer.Ordinal)
                    || lookup.TargetIds.Contains(TargetOf(x.Key), StringComparer.Ordinal)
                )
                .Select(x => RowOf(x.Value, x.Key)),
        ]);

    public override Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PluginContentOptions options,
        CancellationToken ct
    )
    {
        Asked = options;

        return Task.FromResult(
            items
                .Select(x => (x.Key, ItemOf(x.Value).Needs))
                .Where(x => x.Needs is not null && !Has.Contains(x.Needs))
                .ToImmutableDictionary(
                    x => x.Key,
                    x => ImmutableArray.Create(x.Needs!),
                    StringComparer.Ordinal
                )
        );
    }

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        if (Fails is { } failure)
            throw failure;

        if (!batch.DryRun)
        {
            Writes++;

            if (Writing is { } writing)
                await writing();
        }

        var written = ImmutableArray.CreateBuilder<ContentWritten>(batch.Items.Length);

        foreach (var write in batch.Items)
        {
            var item = ItemOf(write.Value);
            var stored = item with { Text = Stores(item.Text!) };

            if (item.Text == REFUSED)
                written.Add(ContentWritten.Refused(write.Key, "Its text is refused."));
            else if (write.TargetId is { } target)
            {
                if (IdOf(target) is not { } id || !Rows.ContainsKey(id))
                {
                    written.Add(ContentWritten.Refused(write.Key, "The note it was is gone."));
                    continue;
                }

                if (!batch.DryRun)
                    Rows[id] = stored;

                written.Add(ContentWritten.Done(write.Key, target));
            }
            else if (Rows.Values.Any(x => x.Name == item.Name))
                written.Add(
                    ContentWritten.Refused(write.Key, $"There is a note {item.Name} already.")
                );
            else if (batch.DryRun)
                written.Add(ContentWritten.Done(write.Key, string.Empty));
            else
            {
                var id = _nextId++;

                Rows[id] = stored;
                written.Add(ContentWritten.Done(write.Key, TargetOf(id)));
            }
        }

        return written.MoveToImmutable();
    }

    public override Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var removed = ImmutableArray.CreateBuilder<ContentWritten>(rows.Length);

        foreach (var row in rows)
        {
            var id = IdOf(row.TargetId) ?? 0;

            if (
                Rows.TryGetValue(id, out var note)
                && note.Text!.StartsWith(HELD, StringComparison.Ordinal)
            )
            {
                removed.Add(ContentWritten.Refused(row.Key, "Players hold it."));
                continue;
            }

            if (!dryRun)
                Rows.Remove(id);

            removed.Add(ContentWritten.Done(row.Key, row.TargetId));
        }

        return Task.FromResult(removed.MoveToImmutable());
    }
}
