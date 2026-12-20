using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// One kind of hotel data a plugin can bring in its <c>content/</c> folder (<c>docs/packs.md</c>):
/// room models, the navigator's tabs, currencies... It is implemented beside the service the
/// panel edits that data through, so an item a plugin brings is checked, saved, logged and
/// reloaded exactly as one staff typed. The plugin system applies the same rules to every
/// section: which items are written, adopted, kept or left waiting, and what the hotel's ledger
/// records of each. A section whose items are one JSON file extends
/// <see cref="JsonContentSection{TItem}"/>.
/// </summary>
public interface IContentSection
{
    /// <summary>
    /// The section's name: its items are <c>content/&lt;name&gt;.json</c> or the folder
    /// <c>content/&lt;name&gt;/</c> in a pack, and the ledger keeps them under it.
    /// </summary>
    public string Name { get; }

    /// <summary>What the panel calls it, as a plural ("Room models").</summary>
    public string Title { get; }

    /// <summary>
    /// Where it comes among the sections of one install, lowest first: a section whose items name
    /// another's (a catalog page a currency) comes after it.
    /// </summary>
    public int Order { get; }

    /// <summary>The permission node that installing a plugin with this section needs.</summary>
    public string InstallNode { get; }

    /// <summary>The permission node that putting this section's rows into a new plugin needs.</summary>
    public string ExportNode { get; }

    /// <summary>
    /// The section's items in the pack whose <c>content/</c> folder is <paramref name="folder"/>,
    /// each in the shape <see cref="ReadAsync"/> answers the hotel's rows in, so two equal items
    /// have equal values. A pack without the section has no items; an item that can't be read is a
    /// fault, and the others are read.
    /// </summary>
    public Task<ContentPack> ReadPackAsync(string folder, CancellationToken ct);

    /// <summary>
    /// The hotel's rows in the pack's shape: those <paramref name="lookup"/> names, by key or by
    /// the id the hotel gave them, or every row a pack may hold when it is null.
    /// </summary>
    public Task<ImmutableArray<ContentRow>> ReadAsync(ContentLookup? lookup, CancellationToken ct);

    /// <summary>
    /// What each of <paramref name="items"/> names that the hotel lacks, by the item's key; a
    /// furni is named as <see cref="ContentNames.Furni"/> names it, so the item is given when
    /// that furni is made. An item with nothing missing is left out.
    /// </summary>
    public Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        CancellationToken ct
    );

    /// <summary>
    /// What the hotel has once <paramref name="item"/> is written, named as
    /// <see cref="MissingAsync"/> names what an item lacks (<see cref="ContentNames"/>): the
    /// currency an achievement pays in. A plan writes nothing, so this is how it knows that
    /// what a later section's item names is on its way in the same plugin, and is no reason to
    /// wait. Most items bring nothing another names.
    /// </summary>
    public ImmutableArray<string> Brings(ContentItem item);

    /// <summary>
    /// Writes the batch through the hotel's own editor: an item without a target is added, one
    /// with a target changes that row. Each item answers the row it became or why the editor
    /// refused it, in the batch's order; a refused item never stops the others.
    /// </summary>
    public Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    );

    /// <summary>
    /// Takes back rows a plugin gave, as its data is deleted with it, each answering in
    /// <paramref name="rows"/>' order. A row players may hold or the hotel stands on (a currency
    /// in wallets, a model rooms are built on) is refused with why, and stays. On a dry run
    /// nothing is removed, and each row answers as it would: that is what an uninstall's plan
    /// lists.
    /// </summary>
    public Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    );

    /// <summary>
    /// The pack files that hold <paramref name="rows"/>, by their path in <c>content/</c>, as
    /// <see cref="ReadPackAsync"/> reads them back.
    /// </summary>
    public IReadOnlyDictionary<string, byte[]> WritePack(ImmutableArray<ContentRow> rows);
}
