using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;

namespace Turbo.Packs.Installing;

/// <summary>
/// What a pack's <c>content/</c> folder brings, installed into the hotel's own tables
/// (<c>docs/packs.md</c>): each section the folder has is read by the <see cref="IContentSection"/>
/// of that name, every item is decided by the same rules (<see cref="PackRules"/>),
/// written through the section, and recorded in the ledger (<see cref="PackLedger"/>).
/// A pack is installed when staff install it (<see cref="PackService"/>), never as the server
/// starts. An item that waits for something the hotel lacks is given once that arrives
/// (<see cref="ArrivedAsync"/>), from the files the server keeps (<see cref="PackStore"/>).
/// Installs and retries take turns.
/// </summary>
internal sealed class PackInstaller(
    IServiceProvider host,
    PackLedger ledger,
    PackStore store,
    ILogger<PackInstaller> logger
) : IInstalledPacks, IPackRetry
{
    private const string FILE_TYPE = ".json";

    /// <summary>
    /// The sections, in install order. Asked for when first needed: a section stands on its
    /// domain's services, and the furni library's own stand on this installer's retry.
    /// </summary>
    private readonly Lazy<ImmutableArray<IContentSection>> _sections = new(() =>
        Ordered(host.GetServices<IContentSection>())
    );

    /// <summary>Held by the one install or retry that is writing.</summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>What has arrived that no retry has looked at yet (<see cref="ArrivedAsync"/>).</summary>
    private readonly ConcurrentQueue<string> _arrived = new();

    private long _revision;

    public long Revision => Interlocked.Read(ref _revision);

    public ImmutableArray<ContentSectionInfo> Sections =>
        [
            .. _sections.Value.Select(x => new ContentSectionInfo(
                x.Name,
                x.Title,
                x.InstallNodes,
                x.ExportNode,
                x.Listed
            )),
        ];

    /// <summary>The section called <paramref name="name"/>; null when this server has none.</summary>
    public IContentSection? Find(string name) =>
        _sections.Value.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// The sections the pack in <paramref name="packFolder"/> brings, by name, whether this
    /// server knows them or not: each JSON file and each folder of its <c>content/</c>.
    /// </summary>
    public static ImmutableArray<string> SectionsIn(string packFolder)
    {
        var folder = Path.Combine(packFolder, PackStore.CONTENT);

        if (!Directory.Exists(folder))
            return [];

        return
        [
            .. Directory
                .EnumerateFileSystemEntries(folder)
                .Select(path =>
                    Directory.Exists(path) ? Path.GetFileName(path)
                    : string.Equals(
                        Path.GetExtension(path),
                        FILE_TYPE,
                        StringComparison.OrdinalIgnoreCase
                    )
                        ? Path.GetFileNameWithoutExtension(path)
                    : null
                )
                .OfType<string>()
                .Where(name => !name.StartsWith('.'))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// What installing the pack in <paramref name="packFolder"/> needs: the nodes of each section
    /// it brings that this server has. One it has not is installed by nobody.
    /// </summary>
    public ImmutableArray<ContentNeed> NeedsOf(string packFolder)
    {
        var folder = Path.Combine(packFolder, PackStore.CONTENT);

        return
        [
            .. SectionsIn(packFolder)
                .Select(Find)
                .OfType<IContentSection>()
                .SelectMany(x =>
                    x.InstallNodesOf(folder).Select(node => new ContentNeed(x.Title, node))
                ),
        ];
    }

    /// <summary>
    /// What <see cref="InstallAsync"/> would do with the pack in <paramref name="packFolder"/>,
    /// with nothing written. It waits for no install: it changes nothing one could trip over.
    /// </summary>
    public Task<PackReport> PlanAsync(
        PackManifest manifest,
        string packFolder,
        PackInstallOptions options,
        CancellationToken ct
    ) => RunAsync(manifest, packFolder, options, dryRun: true, ct);

    /// <summary>
    /// Installs the pack section by section, and answers what became of each item. The files in
    /// <paramref name="arriving"/> are kept as the pack's first; null installs it again from
    /// those the server keeps. A section that fails is reported and the others go on; the version
    /// is recorded as installed only when none failed. What arrived while it ran is retried once
    /// it ends.
    /// </summary>
    public async Task<PackReport> InstallAsync(
        PackManifest manifest,
        string? arriving,
        PackInstallOptions options,
        CancellationToken ct
    )
    {
        PackReport report;

        await _turn.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (arriving is not null)
                store.Keep(manifest.Key, arriving);

            var folder = store.FolderOf(manifest.Key)
                ?? throw new ArgumentException(
                    $"The server has no files of the pack {manifest.Key} any more: upload it again."
                );

            report = await RunAsync(manifest, folder, options, dryRun: false, ct)
                .ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Increment(ref _revision);
            _turn.Release();
        }

        await RetryArrivedAsync(ct).ConfigureAwait(false);

        return report;
    }

    public async Task<ImmutableArray<ContentItem>> ItemsAsync(string section, CancellationToken ct)
    {
        if (Find(section) is not { } found)
            return [];

        var items = ImmutableArray.CreateBuilder<ContentItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (
            var (packKey, known) in await ledger.SectionAsync(section, ct).ConfigureAwait(false)
        )
        {
            if (store.FolderOf(packKey) is not { } packFolder)
                continue;

            var pack = await found
                .ReadPackAsync(Path.Combine(packFolder, PackStore.CONTENT), ct)
                .ConfigureAwait(false);

            foreach (var item in pack.Items)
                if (
                    known.TryGetValue(item.Key, out var state)
                    && state != PackItemState.Removed
                    && seen.Add(item.Key)
                )
                    items.Add(item);
        }

        return items.ToImmutable();
    }

    public Task ArrivedAsync(IReadOnlyCollection<string> arrived, CancellationToken ct)
    {
        foreach (var name in arrived)
            _arrived.Enqueue(name);

        return RetryArrivedAsync(ct);
    }

    /// <summary>
    /// Retries what waited for anything that has arrived, until nothing more arrives: what a
    /// retry gives may be what another item waited for. When an install or a retry is writing,
    /// it is left to that one, which comes here as it ends; that is also where a write a section
    /// makes inside one ends up, so a retry never starts inside another.
    /// </summary>
    private async Task RetryArrivedAsync(CancellationToken ct)
    {
        try
        {
            while (!_arrived.IsEmpty)
            {
                if (!await _turn.WaitAsync(0, ct).ConfigureAwait(false))
                    return;

                try
                {
                    var arrived = new HashSet<string>(StringComparer.Ordinal);

                    while (_arrived.TryDequeue(out var name))
                        arrived.Add(name);

                    await RetryAsync(arrived, ct).ConfigureAwait(false);
                }
                finally
                {
                    Interlocked.Increment(ref _revision);
                    _turn.Release();
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Retrying the items of packs that waited failed");
        }
    }

    /// <summary>
    /// Installs the items that waited for one of <paramref name="arrived"/>, each from its
    /// pack's kept files and by the rules of an install, as the hotel itself and without
    /// replacing anything staff changed: nobody is there to be shown it. Only those items: the
    /// rest of the pack is as its last install left it.
    /// </summary>
    private async Task RetryAsync(HashSet<string> arrived, CancellationToken ct)
    {
        var waiting = (await ledger.LackingAsync(ct).ConfigureAwait(false))
            .Where(x => x.Missing.Any(arrived.Contains))
            .GroupBy(x => x.PackKey, StringComparer.Ordinal);

        foreach (var pack in waiting)
        {
            if (store.FolderOf(pack.Key) is not { } packFolder)
                continue;

            var folder = Path.Combine(packFolder, PackStore.CONTENT);
            var known = await ledger.LoadAsync(pack.Key, ct).ConfigureAwait(false);
            var hotelsOwn = HotelsOwnIn(known);
            // As the hotel itself, and for whoever staff said the pack's rooms are for.
            var options = new PackInstallOptions(default)
            {
                RoomOwner = await ledger.RoomOwnerAsync(pack.Key, ct).ConfigureAwait(false),
            };
            var keys = pack.GroupBy(x => x.Section, StringComparer.Ordinal)
                .ToDictionary(
                    x => x.Key,
                    x => x.Select(item => item.ItemKey).ToHashSet(StringComparer.Ordinal),
                    StringComparer.Ordinal
                );

            foreach (var name in InOrder(keys.Keys))
            {
                if (Find(name) is not { } section)
                    continue;

                try
                {
                    var report = await RunAsync(
                            pack.Key,
                            section,
                            folder,
                            known.GetValueOrDefault(name) ?? [],
                            hotelsOwn,
                            options,
                            dryRun: false,
                            ct,
                            keys[name]
                        )
                        .ConfigureAwait(false);

                    logger.LogInformation(
                        "Retried {Count} {Section} of the pack {PackKey} that waited: {Given} are in the hotel now",
                        report.Items.Length,
                        name,
                        pack.Key,
                        report.Items.Count(x =>
                            x.Outcome is PackOutcome.Given or PackOutcome.Updated
                        )
                    );
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(
                        ex,
                        "Retrying the {Section} of the pack {PackKey} that waited failed",
                        name,
                        pack.Key
                    );
                }
            }
        }
    }

    /// <summary>What the ledger holds of the pack: each item under what it last became.</summary>
    public async Task<ImmutableArray<PackSectionReport>> LedgerAsync(
        string packKey,
        CancellationToken ct
    )
    {
        var known = await ledger.LoadAsync(packKey, ct).ConfigureAwait(false);

        return
        [
            .. InOrder(known.Keys)
                .Select(name => new PackSectionReport(
                    name,
                    Find(name)?.Title ?? name,
                    [
                        .. known[name]
                            .Select(x => new PackItemReport(
                                x.Key,
                                PackRules.OutcomeOf(x.Value.State),
                                x.Value.TargetId,
                                x.Value.Missing,
                                x.Value.Reason
                            )),
                    ],
                    [],
                    null
                )),
        ];
    }

    /// <summary>
    /// The hotel's rows <paramref name="selections"/> name, as the files of a new pack: each by
    /// its path from the pack's root. Throws <see cref="ArgumentException"/> for a section this
    /// server has not, one chosen twice, a key the section has no row under, or a section that
    /// does not list its rows chosen whole.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, byte[]>> ExportAsync(
        ImmutableArray<ContentSelection> selections,
        CancellationToken ct
    )
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var chosen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var selection in selections)
        {
            var section = Find(selection.Section)
                ?? throw new ArgumentException(
                    $"There is no content section called {selection.Section}."
                );

            if (!chosen.Add(section.Name))
                throw new ArgumentException($"{section.Title} are chosen twice.");

            if (!section.Listed && selection.Keys is null)
                throw new ArgumentException($"{section.Title} are chosen one by one.");

            // Rows that are not listed have no key of their own: they are named by their id.
            var rows = await section
                .ReadAsync(
                    selection.Keys is not { } keys ? null
                        : section.Listed ? new ContentLookup(keys, [])
                        : new ContentLookup([], keys),
                    ct
                )
                .ConfigureAwait(false);

            if (
                selection.Keys is { } asked
                && asked
                    .Except(
                        rows.Select(x => section.Listed ? x.Key : x.TargetId),
                        StringComparer.Ordinal
                    )
                    .FirstOrDefault()
                    is { } absent
            )
                throw new ArgumentException($"{section.Title}: the hotel has no {absent}.");

            if (rows.IsEmpty)
                continue;

            foreach (
                var (path, bytes) in await section.WritePackAsync(rows, ct).ConfigureAwait(false)
            )
                files[$"{PackStore.CONTENT}/{path}"] = bytes;
        }

        return files;
    }

    /// <summary>These section names in install order; those this server has not, after, by name.</summary>
    public IEnumerable<string> InOrder(IEnumerable<string> names)
    {
        var all = names.ToHashSet(StringComparer.Ordinal);

        return _sections
            .Value.Select(x => x.Name)
            .Where(all.Contains)
            .Concat(all.Where(x => Find(x) is null).Order(StringComparer.Ordinal));
    }

    private async Task<PackReport> RunAsync(
        PackManifest manifest,
        string packFolder,
        PackInstallOptions options,
        bool dryRun,
        CancellationToken ct
    )
    {
        var packKey = manifest.Key;
        var folder = Path.Combine(packFolder, PackStore.CONTENT);
        var known = await ledger.LoadAsync(packKey, ct).ConfigureAwait(false);
        var reports = ImmutableArray.CreateBuilder<PackSectionReport>();
        // Whose the pack's rooms become is said once and holds from then on: for a room that
        // waits, and for one a later version adds.
        var remembered = await ledger.RoomOwnerAsync(packKey, ct).ConfigureAwait(false);
        var roomOwner = options.RoomOwner is { } asked
            ? asked.Trim() is { Length: > 0 } player
                ? player
                : null
            : remembered;

        options = options with { RoomOwner = roomOwner };

        if (!dryRun)
            await ledger.ArriveAsync(manifest, roomOwner, ct).ConfigureAwait(false);

        var failed = false;
        // A plan writes nothing, so what its earlier sections would give is not in the hotel
        // for a later one to find: it is kept here, by the names a later item may wait for.
        var coming = dryRun ? new HashSet<string>(StringComparer.Ordinal) : null;
        var hotelsOwn = HotelsOwnIn(known);

        foreach (var name in InOrder(SectionsIn(packFolder)))
        {
            if (Find(name) is not { } section)
            {
                reports.Add(
                    new PackSectionReport(
                        name,
                        name,
                        [],
                        [],
                        $"This server has no content section called {name}."
                    )
                );
                continue;
            }

            try
            {
                var report = await RunAsync(
                        packKey,
                        section,
                        folder,
                        known.GetValueOrDefault(name) ?? [],
                        hotelsOwn,
                        options,
                        dryRun,
                        ct,
                        coming: coming
                    )
                    .ConfigureAwait(false);

                reports.Add(report);
                hotelsOwn[name] =
                [
                    .. report
                        .Items.Where(x =>
                            x
                                is {
                                    Conflict: PackConflict.HotelsOwn,
                                    Outcome: PackOutcome.Kept or PackOutcome.Refused,
                                }
                        )
                        .Select(x => x.Key),
                ];
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(
                    ex,
                    "Installing the {Section} of the pack {PackKey} failed",
                    name,
                    packKey
                );

                failed = true;
                reports.Add(
                    new PackSectionReport(
                        name,
                        section.Title,
                        [],
                        [],
                        $"It could not be installed: {ex.Message}"
                    )
                );
            }
        }

        if (!dryRun && !failed)
            await ledger.InstalledAsync(manifest, ct).ConfigureAwait(false);

        // Once every section has written and deleted, and the ledger says so: what a section
        // ends an install with (the catalog's publish) is of the whole install.
        if (!dryRun)
            for (var i = 0; i < reports.Count; i++)
            {
                var report = reports[i];

                if (!ChangedRows(report) || Find(report.Section) is not { } section)
                    continue;

                try
                {
                    await section
                        .InstalledAsync(new ContentActor(packKey, options.Actor), options, ct)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(
                        ex,
                        "Finishing the {Section} of the pack {PackKey} failed",
                        report.Section,
                        packKey
                    );

                    reports[i] = report with
                    {
                        Error = $"Its rows are in the hotel, but it could not finish: {ex.Message}",
                    };
                }
            }

        return new PackReport(packKey, manifest.Version, reports.ToImmutable())
        {
            RoomOwner = roomOwner,
        };
    }

    /// <summary>The items the ledger says the hotel kept a row of its own for, by section.</summary>
    private static Dictionary<string, HashSet<string>> HotelsOwnIn(
        IReadOnlyDictionary<string, Dictionary<string, LedgerItem>> known
    ) =>
        known.ToDictionary(
            x => x.Key,
            x =>
                x.Value.Where(item => item.Value.State == PackItemState.Kept)
                    .Select(item => item.Key)
                    .ToHashSet(StringComparer.Ordinal),
            StringComparer.Ordinal
        );

    /// <summary>Whether an install added, changed or deleted a row of the section.</summary>
    private static bool ChangedRows(PackSectionReport report) =>
        report.Items.Any(x =>
            x.Outcome is PackOutcome.Given or PackOutcome.Updated or PackOutcome.Pruned
        );

    private async Task<PackSectionReport> RunAsync(
        string packKey,
        IContentSection section,
        string folder,
        Dictionary<string, LedgerItem> known,
        IReadOnlyDictionary<string, HashSet<string>> hotelsOwn,
        PackInstallOptions options,
        bool dryRun,
        CancellationToken ct,
        IReadOnlySet<string>? only = null,
        HashSet<string>? coming = null
    )
    {
        var pack = await section.ReadPackAsync(folder, ct).ConfigureAwait(false);

        // A retry is of the items that waited, and of nothing else the pack holds.
        if (only is not null)
            pack = pack with { Items = [.. pack.Items.Where(x => only.Contains(x.Key))] };

        if (pack.Items.IsEmpty)
            return new PackSectionReport(section.Name, section.Title, [], pack.Faults, null);

        var rows = await section
            .ReadAsync(
                new ContentLookup(
                    [.. pack.Items.Select(x => x.Key)],
                    [
                        .. pack
                            .Items.Select(x => GivenRowOf(known.GetValueOrDefault(x.Key)))
                            .OfType<string>()
                            .Distinct(StringComparer.Ordinal),
                    ]
                ),
                ct
            )
            .ConfigureAwait(false);
        var byKey = new Dictionary<string, ContentRow>(StringComparer.Ordinal);
        var byTarget = new Dictionary<string, ContentRow>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            byKey.TryAdd(row.Key, row);
            byTarget.TryAdd(row.TargetId, row);
        }

        // The hotel's row an item is about: the one the pack gave, or else the one of its key.
        ContentRow? RowOf(string key) =>
            GivenRowOf(known.GetValueOrDefault(key)) is { } id
            && byTarget.TryGetValue(id, out var given)
                ? given
                : byKey.GetValueOrDefault(key);

        PackDecision Decide(ContentItem item, bool missing)
        {
            var entry = known.GetValueOrDefault(item.Key);

            return PackRules.Decide(
                item,
                entry,
                GivenRowOf(entry) is { } id ? byTarget.GetValueOrDefault(id) : null,
                byKey.GetValueOrDefault(item.Key),
                missing,
                only is null ? options.ChoiceOf(section.Name, item.Key) : false,
                section
            );
        }

        // What an item names is asked only of those that would be written: one the hotel has
        // already is settled whatever it names, and a whole room is costly to look through.
        var lacking = await section
            .MissingAsync([.. pack.Items.Where(x => Decide(x, false).Write)], options, ct)
            .ConfigureAwait(false);
        var decided = new List<(
            ContentItem Item,
            LedgerItem? Ledger,
            PackDecision Decision,
            ImmutableArray<string> Missing
        )>(pack.Items.Length);

        // The items of a plan whose every missing name an earlier section of the pack brings.
        var assumed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in pack.Items)
        {
            var missing =
                lacking.TryGetValue(item.Key, out var names) && !names.IsDefault ? names : [];

            if (coming is not null && !missing.IsEmpty)
            {
                missing = [.. missing.Where(x => !coming.Contains(x))];

                if (missing.IsEmpty)
                    assumed.Add(item.Key);
            }

            decided.Add(
                (item, known.GetValueOrDefault(item.Key), Decide(item, !missing.IsEmpty), missing)
            );
        }

        // The editor would check an assumed item against rows the plan has not written, and
        // refuse it for lacking what the install brings first: it is taken to be given.
        ImmutableArray<ContentWrite> writes =
        [
            .. decided
                .Where(x => x.Decision.Write && !assumed.Contains(x.Item.Key))
                .Select(x => new ContentWrite(x.Item.Key, x.Item.Value, x.Decision.TargetId)),
        ];
        var written = new Dictionary<string, ContentWritten>(StringComparer.Ordinal);

        foreach (var (item, _, decision, _) in decided)
            if (decision.Write && assumed.Contains(item.Key))
                written[item.Key] = ContentWritten.Done(
                    item.Key,
                    decision.TargetId ?? string.Empty
                );

        if (!writes.IsEmpty)
            foreach (
                var answer in await section
                    .WriteAsync(
                        new ContentBatch(
                            writes,
                            new ContentActor(packKey, options.Actor),
                            dryRun,
                            options
                        )
                        {
                            Folder = folder,
                            HotelsOwn = hotelsOwn,
                        },
                        ct
                    )
                    .ConfigureAwait(false)
            )
                written.TryAdd(answer.Key, answer);

        // What was written is recorded whatever became of whoever asked: a row the ledger does
        // not know is given again by the next install, and a room has no key to be found by.
        var after = dryRun ? ct : CancellationToken.None;
        var stored = dryRun
            ? []
            : await StoredAsync(section, written.Values, after).ConfigureAwait(false);
        var items = ImmutableArray.CreateBuilder<PackItemReport>(decided.Count);
        var next = new Dictionary<string, LedgerItem>(StringComparer.Ordinal);

        foreach (var (item, entry, decision, missing) in decided)
        {
            var answer = decision.Write ? written.GetValueOrDefault(item.Key) : null;
            var (report, kept) = PackRules.Settle(
                item,
                entry,
                decision,
                missing,
                answer,
                answer?.TargetId is { } id ? stored.GetValueOrDefault(id) : null,
                section
            );

            // The two values are for staff to compare: a row they deleted leaves nothing to.
            items.Add(
                decision.Conflict is not { } conflict ? report
                : RowOf(item.Key)?.Value is { } value
                    ? report with
                    {
                        Conflict = conflict,
                        HotelValue = section.Compared(value),
                        PackValue = section.Compared(item.Value),
                    }
                : report with { Conflict = conflict }
            );
            next[item.Key] = kept;

            if (report.Outcome is not (PackOutcome.Given or PackOutcome.Updated))
                continue;

            var brings = section.Brings(item);

            coming?.UnionWith(brings);

            // What is given, or brought up to date, may hold what an item of a later section, or
            // of another pack, waited for: it is retried once this install or retry ends.
            if (!dryRun)
                foreach (var name in brings)
                    _arrived.Enqueue(name);
        }

        if (!dryRun)
            await ledger.SaveAsync(packKey, section.Name, next, after).ConfigureAwait(false);

        // Only a whole read tells what the pack no longer has: a retry is of some items, and
        // an item that can't be read may be one the ledger knows.
        if (only is null && section is IPruningContentSection pruning && pack.Faults.IsEmpty)
            items.AddRange(
                await DroppedAsync(packKey, pruning, known, next, options, dryRun, after)
                    .ConfigureAwait(false)
            );

        return new PackSectionReport(
            section.Name,
            section.Title,
            items.ToImmutable(),
            pack.Faults,
            null
        );
    }

    /// <summary>
    /// What becomes of the rows the pack added to a section that prunes, whose items it no
    /// longer has (<paramref name="packed"/> is what it has). Each is named as dropped; when
    /// the install prunes, one still as given is deleted through the section and forgotten,
    /// and one staff changed, or that the section won't let go, stays and says why. A row
    /// the hotel had already is never the pack's to delete.
    /// </summary>
    private async Task<ImmutableArray<PackItemReport>> DroppedAsync(
        string packKey,
        IPruningContentSection section,
        Dictionary<string, LedgerItem> known,
        Dictionary<string, LedgerItem> packed,
        PackInstallOptions options,
        bool dryRun,
        CancellationToken ct
    )
    {
        var gone = known
            .Where(x =>
                !packed.ContainsKey(x.Key)
                && x.Value is { State: PackItemState.Given, TargetId: not null }
            )
            .OrderBy(x => x.Key, StringComparer.Ordinal)
            .ToList();

        if (gone.Count == 0)
            return [];

        var rows = new Dictionary<string, ContentRow>(StringComparer.Ordinal);

        foreach (
            var row in await section
                .ReadAsync(new ContentLookup([], [.. gone.Select(x => x.Value.TargetId!)]), ct)
                .ConfigureAwait(false)
        )
            rows.TryAdd(row.TargetId, row);

        var reports = ImmutableArray.CreateBuilder<PackItemReport>(gone.Count);
        var forgotten = new List<string>();
        var leaving = new List<(string Key, ContentRow Row)>();

        foreach (var (key, entry) in gone)
        {
            // A row staff deleted already leaves nothing to name.
            if (!rows.TryGetValue(entry.TargetId!, out var row))
            {
                if (options.Prune)
                    forgotten.Add(key);

                continue;
            }

            if (!options.Prune)
                reports.Add(
                    new(
                        key,
                        PackOutcome.Dropped,
                        row.TargetId,
                        [],
                        section.WhyRowsStay is { } why
                            ? $"{PackRules.DROPPED_KEPT} {why}"
                            : PackRules.DROPPED
                    )
                );
            else if (section.Updates && PackRules.HashOf(section, row.Value) != entry.GivenHash)
                reports.Add(
                    new(key, PackOutcome.Kept, row.TargetId, [], PackRules.DROPPED_CHANGED)
                );
            else
                leaving.Add((key, row));
        }

        if (leaving.Count > 0)
        {
            var answers = await section
                .RemoveAsync(
                    [.. leaving.Select(x => x.Row)],
                    new ContentActor(packKey, options.Actor),
                    dryRun,
                    ct
                )
                .ConfigureAwait(false);

            foreach (var ((key, row), answer) in leaving.Zip(answers))
                if (answer.Refusal is { } refusal)
                    reports.Add(
                        new(
                            key,
                            PackOutcome.Kept,
                            row.TargetId,
                            [],
                            $"{PackRules.DROPPED_KEPT} {refusal}"
                        )
                    );
                else
                {
                    reports.Add(new(key, PackOutcome.Pruned, null, [], null));
                    forgotten.Add(key);
                }
        }

        if (!dryRun)
            await ledger.DropAsync(packKey, section.Name, forgotten, ct).ConfigureAwait(false);

        return reports.ToImmutable();
    }

    /// <summary>
    /// The rows <paramref name="written"/> became, as the hotel has them now, by their id.
    /// </summary>
    private static async Task<Dictionary<string, string>> StoredAsync(
        IContentSection section,
        IEnumerable<ContentWritten> written,
        CancellationToken ct
    )
    {
        ImmutableArray<string> ids =
        [
            .. written.Select(x => x.TargetId).OfType<string>().Distinct(StringComparer.Ordinal),
        ];
        var stored = new Dictionary<string, string>(StringComparer.Ordinal);

        if (ids.IsEmpty)
            return stored;

        foreach (
            var row in await section.ReadAsync(new ContentLookup([], ids), ct).ConfigureAwait(false)
        )
            stored.TryAdd(row.TargetId, row.Value);

        return stored;
    }

    /// <summary>The hotel's row the ledger says the pack gave or adopted; null when it says none.</summary>
    private static string? GivenRowOf(LedgerItem? entry) =>
        entry is { State: PackItemState.Given or PackItemState.Adopted } ? entry.TargetId : null;

    private static ImmutableArray<IContentSection> Ordered(IEnumerable<IContentSection> sections)
    {
        ImmutableArray<IContentSection> ordered =
        [
            .. sections.OrderBy(x => x.Order).ThenBy(x => x.Name, StringComparer.Ordinal),
        ];

        if (
            ordered
                .GroupBy(x => x.Name, StringComparer.Ordinal)
                .FirstOrDefault(x => x.Count() > 1) is
            { } twice
        )
            throw new InvalidOperationException(
                $"Two content sections are called {twice.Key}: {string.Join(", ", twice.Select(x => x.GetType().Name))}."
            );

        return ordered;
    }
}
