using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Packs;

/// <summary>
/// One kind of hotel data a pack can bring in its <c>content/</c> folder (<c>docs/packs.md</c>):
/// room models, the navigator's tabs, currencies... It is implemented beside the service the
/// panel edits that data through, so an item a pack brings is checked, saved, logged and
/// reloaded exactly as one staff typed. The installer applies the same rules to every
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

    /// <summary>The permission node that installing a pack with this section needs.</summary>
    public string InstallNode { get; }

    /// <summary>
    /// Every node an install of this section may need: <see cref="InstallNode"/>, unless the
    /// section holds data that staff change under several (the pictures of <c>c_images</c>, where
    /// the catalog's are the catalog's).
    /// </summary>
    public ImmutableArray<string> InstallNodes => [InstallNode];

    /// <summary>
    /// The nodes, of <see cref="InstallNodes"/>, that installing what the pack whose
    /// <c>content/</c> folder is <paramref name="folder"/> brings of this section needs.
    /// </summary>
    public ImmutableArray<string> InstallNodesOf(string folder) => InstallNodes;

    /// <summary>The permission node that putting this section's rows into a new pack needs.</summary>
    public string ExportNode { get; }

    /// <summary>
    /// Whether a row the pack gave follows the pack: a later version's value is written over it.
    /// False for what is made once and is then its owner's to change (a room): the pack never
    /// writes that row again, whatever a later version holds, and it is never compared with a
    /// pack's.
    /// </summary>
    public bool Updates { get; }

    /// <summary>
    /// Whether the hotel's rows can be listed for staff to choose from, and a new pack can take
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
    public Task<PackItems> ReadPackAsync(string folder, CancellationToken ct);

    /// <summary>
    /// The hotel's rows in the pack's shape: those <paramref name="lookup"/> names, by key or by
    /// the id the hotel gave them, or every row a pack may hold when it is null. A section that
    /// is not <see cref="Listed"/> answers only by id, and none for null; one that never
    /// <see cref="Updates"/> may answer a row without a value, which nothing then reads.
    /// </summary>
    public Task<ImmutableArray<ContentRow>> ReadAsync(ContentLookup? lookup, CancellationToken ct);

    /// <summary>
    /// The rows a new pack takes along when another of its rows names one
    /// (<see cref="UsesAsync"/>): those the hotel made or changed. Every row it lists, unless the
    /// section also lists what another hotel has anyway (Habbo's chat styles, duckets).
    /// </summary>
    public Task<ImmutableArray<ContentRow>> OwnAsync(CancellationToken ct) => ReadAsync(null, ct);

    /// <summary>
    /// What each of <paramref name="rows"/> names that is a row of its own, by the row's key, so a
    /// new pack brings it along (<see cref="ContentUse"/>). It follows what each of those names in
    /// turn, so a row says only what it names itself. Most sections' rows name nothing.
    /// </summary>
    public Task<ImmutableDictionary<string, ImmutableArray<ContentUse>>> UsesAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    ) => Task.FromResult(ImmutableDictionary<string, ImmutableArray<ContentUse>>.Empty);

    /// <summary>What staff choosing the rows of a new pack are shown of one; nothing for a row whose key says it.</summary>
    public ContentLabel LabelOf(ContentRow row) => ContentLabel.None;

    /// <summary>
    /// What each of <paramref name="items"/> names that the hotel lacks, by the item's key; a
    /// furni is named as <see cref="ContentNames.Furni"/> names it, so the item is given when
    /// that furni is made. An item with nothing missing is left out. Asked of the items that
    /// would be written, not of those the hotel has already.
    /// </summary>
    public Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PackInstallOptions options,
        CancellationToken ct
    );

    /// <summary>
    /// What the hotel has once <paramref name="item"/> is written, named as
    /// <see cref="MissingAsync"/> names what an item lacks (<see cref="ContentNames"/>): the
    /// currency an achievement pays in. A plan writes nothing, so this is how it knows that
    /// what a later section's item names is on its way in the same pack, and is no reason to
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
    /// What the section ends an install with, once every section of the pack has written and
    /// deleted what the install asked: the catalog's sections publish it when staff asked, so
    /// what goes live has the pages the install deleted gone too. Asked only of a section the
    /// install added, changed or deleted a row of, and never on a plan. Most sections end with
    /// nothing.
    /// </summary>
    public Task InstalledAsync(
        ContentActor actor,
        PackInstallOptions options,
        CancellationToken ct
    ) => Task.CompletedTask;

    /// <summary>
    /// What of a value tells whether a row is still as the pack gave it: the value, unless the
    /// section leaves out what staff change without the row becoming theirs (where a catalog
    /// page sits). The ledger compares and hashes this, never the value itself, and it is what
    /// staff are shown of both where the hotel differs from the pack.
    /// </summary>
    public string Compared(string value) => value;

    /// <summary>
    /// The value of <paramref name="row"/> to compare with <paramref name="item"/>, the pack's item
    /// that is about it: the row's own, unless another section gave part of the row
    /// (<see cref="ContentRow.SharedWith"/>) and the item leaves that part to it. What the item does
    /// not say is then no difference, and nobody's change.
    /// </summary>
    public string ValueFor(ContentRow row, ContentItem item) => row.Value;

    /// <summary>
    /// Whether <paramref name="row"/> is what the server itself gives the hotel, as it gave it (a
    /// fridge with Habbo's drinks): nobody at the hotel chose it, so an install gives the
    /// pack's over it without asking staff. False for most sections, whose rows all come from
    /// staff or a pack.
    /// </summary>
    public bool IsBuiltIn(ContentRow row) => false;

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
