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
    /// Whether a row the plugin gave follows the plugin: a later version's value is written over
    /// it while staff have left it as it was given. False for what is made once and is then its
    /// owner's to change (a room): the plugin never writes that row again, whatever a later
    /// version holds, and it is never compared with a pack's.
    /// </summary>
    public bool Updates { get; }

    /// <summary>
    /// Whether an install may delete the rows the plugin gave whose items its pack no longer
    /// has, when it is asked to (<see cref="PluginContentOptions.Prune"/>): for a section a
    /// pack holds the whole of, as a catalogue's pages. A row of any other section stays when
    /// its item leaves the pack, and goes only with the plugin's data.
    /// </summary>
    public bool Prunes => false;

    /// <summary>
    /// Whether the hotel's rows can be listed for staff to choose from, and a new plugin can take
    /// them all. False for a table players fill (rooms): its rows have no key of their own, so
    /// one is chosen by the id the hotel gave it, and no row of the hotel is ever taken for the
    /// one a pack names.
    /// </summary>
    public bool Listed { get; }

    /// <summary>
    /// The section's items in the pack whose <c>content/</c> folder is <paramref name="folder"/>,
    /// each in the shape <see cref="ReadAsync"/> answers the hotel's rows in, so two equal items
    /// have equal values. A pack without the section has no items; an item that can't be read is a
    /// fault, and the others are read.
    /// </summary>
    public Task<ContentPack> ReadPackAsync(string folder, CancellationToken ct);

    /// <summary>
    /// The hotel's rows in the pack's shape: those <paramref name="lookup"/> names, by key or by
    /// the id the hotel gave them, or every row a pack may hold when it is null. A section that
    /// is not <see cref="Listed"/> answers only by id, and none for null; one that never
    /// <see cref="Updates"/> may answer a row without a value, which nothing then reads.
    /// </summary>
    public Task<ImmutableArray<ContentRow>> ReadAsync(ContentLookup? lookup, CancellationToken ct);

    /// <summary>
    /// What each of <paramref name="items"/> names that the hotel lacks, by the item's key; a
    /// furni is named as <see cref="ContentNames.Furni"/> names it, so the item is given when
    /// that furni is made. An item with nothing missing is left out. Asked of the items that
    /// would be written, not of those the hotel has already.
    /// </summary>
    public Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PluginContentOptions options,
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
    /// What the section ends an install with, once every section of the plugin has written and
    /// deleted what the install asked: the catalog's sections publish it when staff asked, so
    /// what goes live has the pages the install deleted gone too. Asked only of a section the
    /// install added, changed or deleted a row of, and never on a plan. Most sections end with
    /// nothing.
    /// </summary>
    public Task InstalledAsync(
        ContentActor actor,
        PluginContentOptions options,
        CancellationToken ct
    ) => Task.CompletedTask;

    /// <summary>
    /// What of a value tells whether a row is still as the plugin gave it: the value, unless the
    /// section leaves out what staff change without the row becoming theirs (where a catalog
    /// page sits). The ledger compares and hashes this, never the value itself.
    /// </summary>
    public string Compared(string value) => value;

    /// <summary>
    /// Whether <paramref name="row"/> is what the server itself gives the hotel, as it gave it (a
    /// fridge with Habbo's drinks): nobody at the hotel chose it, so an install gives the
    /// plugin's over it without being asked to replace the hotel's own, and
    /// <see cref="RemoveAsync"/> puts the server's back. False for most sections, whose rows all
    /// come from staff or a plugin.
    /// </summary>
    public bool IsBuiltIn(ContentRow row) => false;

    /// <summary>
    /// What <see cref="RemoveAsync"/> would answer for <paramref name="rows"/> once the rows
    /// <paramref name="leaving"/> names are gone, with nothing removed: the rows of the plugin's
    /// later sections that the same uninstall takes back first, each named as
    /// <see cref="ContentNames.Row"/> names it. A section whose rows another's hold in place (a
    /// bundle the furni drawn from it) says here that those no longer do; every other section
    /// answers as its dry run does.
    /// </summary>
    public Task<ImmutableArray<ContentWritten>> PlanRemovalAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        IReadOnlySet<string> leaving,
        CancellationToken ct
    ) => RemoveAsync(rows, actor, dryRun: true, ct);

    /// <summary>
    /// The pack files that hold <paramref name="rows"/>, by their path in <c>content/</c>, as
    /// <see cref="ReadPackAsync"/> reads them back. A row that went since it was read is left
    /// out.
    /// </summary>
    public Task<IReadOnlyDictionary<string, byte[]>> WritePackAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    );
}
