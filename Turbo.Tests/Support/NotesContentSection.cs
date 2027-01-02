using System.Collections.Immutable;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Tests.Support;

/// <summary>
/// A content section over a list in memory, for tests of what installing a pack does with any
/// section: notes by name. It behaves as a hotel's editor would where a test needs it to: a note
/// whose text is <see cref="REFUSED"/> is refused, and one that needs something
/// <see cref="Has"/> lacks is missing it. A note brings its own name: what a note of a later
/// section may need, and what it needs is a note of <see cref="NeedsOf"/> as a new pack is made. <see cref="PruningNotesContentSection"/> is one whose notes may be deleted
/// with their items.
/// </summary>
internal class NotesContentSection(string name = "notes", string title = "Notes", int order = 1)
    : JsonContentSection<NoteContentItem>
{
    /// <summary>
    /// The nodes of the hotel's own content sections: the panel resolves only nodes the hotel
    /// registers, so one made up here would be held by nobody.
    /// </summary>
    public const string INSTALL_NODE = PermissionNodes.Content.MANAGE;
    public const string EXPORT_NODE = PermissionNodes.Admin.GAMEDATA_VIEW;
    public const string REFUSED = "refuse me";

    private int _nextId = 1;

    /// <summary>The hotel's notes, by id.</summary>
    public Dictionary<int, NoteContentItem> Rows { get; } = [];

    /// <summary>What a note may need that the hotel has.</summary>
    public HashSet<string> Has { get; } = new(StringComparer.Ordinal);

    /// <summary>The section whose note one needs; null for this one.</summary>
    public string? NeedsOf { get; init; }

    /// <summary>The notes that are on every hotel, which a pack names and never brings along.</summary>
    public HashSet<string> EveryHotels { get; } = new(StringComparer.Ordinal);

    /// <summary>How the hotel stores a note's text: as it came, unless a test says otherwise.</summary>
    public Func<string, string> Stores { get; set; } = text => text;

    /// <summary>What a write throws, for a section whose editor fails.</summary>
    public Exception? Fails { get; set; }

    /// <summary>The batches written for real, dry runs left out.</summary>
    public int Writes { get; private set; }

    /// <summary>How the content was last asked for: the options of the install that ran it.</summary>
    public PackInstallOptions? Asked { get; private set; }

    /// <summary>What a real write does first: a write that itself changes what the hotel has.</summary>
    public Func<Task>? Writing { get; set; }

    public override string Name => name;

    public override string Title => title;

    public override int Order => order;

    public override string InstallNode => INSTALL_NODE;

    public override string ExportNode => EXPORT_NODE;

    /// <summary>A note staff made, or what they changed one to; answers its id.</summary>
    public int Put(string note, string text, string? needs = null)
    {
        var id = Rows.FirstOrDefault(x => x.Value.Name == note).Key is > 0 and var known
            ? known
            : _nextId++;

        Rows[id] = new NoteContentItem(note, text, needs);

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

    protected override IEnumerable<ContentUse> Uses(NoteContentItem item) =>
        item.Needs is { } needs
            ? [new ContentUse($"note {needs}", [(NeedsOf ?? Name, needs)])]
            : [];

    protected override ContentLabel LabelOf(NoteContentItem item) => new(item.Text);

    public override async Task<ImmutableArray<ContentRow>> OwnAsync(CancellationToken ct) =>
        [.. (await ReadAsync(null, ct)).Where(x => !EveryHotels.Contains(x.Key))];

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
        PackInstallOptions options,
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
}
