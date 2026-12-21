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
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Plugins.Content;

/// <summary>
/// What a plugin's <c>content/</c> folder brings, installed into the hotel's own tables
/// (<c>docs/packs.md</c>): each section the folder has is read by the <see cref="IContentSection"/>
/// of that name, every item is decided by the same rules (<see cref="PluginContentRules"/>),
/// written through the section, and recorded in the ledger (<see cref="PluginContentLedger"/>).
/// Content is installed when staff install, update or roll back the plugin
/// (<see cref="PluginAdministration"/>), never as a plugin loads or the server starts. An item
/// that waits for something the hotel lacks is given once that arrives
/// (<see cref="ArrivedAsync"/>). Installs and retries take turns.
/// </summary>
internal sealed class PluginContent(
    IServiceProvider host,
    PluginContentLedger ledger,
    ILogger<PluginContent> logger
) : IInstalledPluginContent, IPluginContentRetry
{
    /// <summary>The folder of a plugin that holds its content.</summary>
    public const string FOLDER = "content";

    private const string FILE_TYPE = ".json";

    /// <summary>
    /// The sections, in install order. Asked for when first needed: a section stands on its
    /// domain's services, which are not all there while the plugin system is being put together.
    /// </summary>
    private readonly Lazy<ImmutableArray<IContentSection>> _sections = new(() =>
        Ordered(host.GetServices<IContentSection>())
    );

    /// <summary>Where each plugin lies; none on a host without the plugin system.</summary>
    private readonly Lazy<PluginManager?> _plugins = new(() => host.GetService<PluginManager>());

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
                x.InstallNode,
                x.ExportNode,
                x.Listed
            )),
        ];

    /// <summary>The section called <paramref name="name"/>; null when this server has none.</summary>
    public IContentSection? Find(string name) =>
        _sections.Value.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// The sections the plugin in <paramref name="pluginFolder"/> brings, by name, whether this
    /// server knows them or not: each JSON file and each folder of its <c>content/</c>.
    /// </summary>
    public static ImmutableArray<string> SectionsIn(string pluginFolder)
    {
        var folder = Path.Combine(pluginFolder, FOLDER);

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

    /// <summary>What <see cref="InstallAsync"/> would do, with nothing written.</summary>
    public Task<PluginContentReport> PlanAsync(
        string pluginKey,
        string pluginFolder,
        string version,
        PluginContentOptions options,
        CancellationToken ct
    ) => RunAsync(pluginKey, pluginFolder, version, options, dryRun: true, ct);

    /// <summary>
    /// Installs the content of the plugin in <paramref name="pluginFolder"/>, section by section,
    /// and answers what became of each item. A section that fails is reported and the others go
    /// on; the plugin's version is recorded as installed only when none failed.
    /// </summary>
    public Task<PluginContentReport> InstallAsync(
        string pluginKey,
        string pluginFolder,
        string version,
        PluginContentOptions options,
        CancellationToken ct
    ) =>
        InTurnAsync(
            () => RunAsync(pluginKey, pluginFolder, version, options, dryRun: false, ct),
            ct
        );

    /// <summary>
    /// A change to what plugins gave the hotel (an install, a plugin's content taken back) in
    /// its turn among them and the retries. What arrived while it ran is retried once it ends.
    /// </summary>
    public async Task<T> InTurnAsync<T>(Func<Task<T>> change, CancellationToken ct)
    {
        T result;

        await _turn.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            result = await change().ConfigureAwait(false);
        }
        finally
        {
            Changed();
            _turn.Release();
        }

        await RetryArrivedAsync(ct).ConfigureAwait(false);

        return result;
    }

    /// <summary>
    /// What <see cref="ItemsAsync"/> answers may have changed: content was installed, retried
    /// or taken back, or a plugin's folder went with the plugin.
    /// </summary>
    public void Changed() => Interlocked.Increment(ref _revision);

    public async Task<ImmutableArray<ContentItem>> ItemsAsync(string section, CancellationToken ct)
    {
        if (Find(section) is not { } found)
            return [];

        var items = ImmutableArray.CreateBuilder<ContentItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (
            var (pluginKey, known) in await ledger.SectionAsync(section, ct).ConfigureAwait(false)
        )
        {
            if (_plugins.Value?.FolderOf(pluginKey) is not { } pluginFolder)
                continue;

            var pack = await found
                .ReadPackAsync(Path.Combine(pluginFolder, FOLDER), ct)
                .ConfigureAwait(false);

            foreach (var item in pack.Items)
                if (
                    known.TryGetValue(item.Key, out var state)
                    && state != PluginContentState.Removed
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
                    Changed();
                    _turn.Release();
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Retrying the plugin content that waited failed");
        }
    }

    /// <summary>
    /// Installs the items that waited for one of <paramref name="arrived"/>, each from its
    /// plugin's folder and by the rules of an install, as the hotel itself and without
    /// overwriting anything. Only those items: the rest of the plugin's content is as its last
    /// install left it.
    /// </summary>
    private async Task RetryAsync(HashSet<string> arrived, CancellationToken ct)
    {
        var waiting = (await ledger.LackingAsync(ct).ConfigureAwait(false))
            .Where(x => x.Missing.Any(arrived.Contains))
            .GroupBy(x => x.PluginKey, StringComparer.Ordinal);

        foreach (var plugin in waiting)
        {
            if (_plugins.Value?.FolderOf(plugin.Key) is not { } pluginFolder)
                continue;

            var folder = Path.Combine(pluginFolder, FOLDER);
            var known = await ledger.LoadAsync(plugin.Key, ct).ConfigureAwait(false);
            // As the hotel itself, and for whoever staff said the plugin's rooms are for.
            var options = new PluginContentOptions(default)
            {
                RoomOwner = await ledger.RoomOwnerAsync(plugin.Key, ct).ConfigureAwait(false),
            };
            var keys = plugin
                .GroupBy(x => x.Section, StringComparer.Ordinal)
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
                            plugin.Key,
                            section,
                            folder,
                            known.GetValueOrDefault(name) ?? [],
                            options,
                            dryRun: false,
                            ct,
                            keys[name]
                        )
                        .ConfigureAwait(false);

                    logger.LogInformation(
                        "Retried {Count} {Section} of the plugin {PluginKey} that waited: {Given} are in the hotel now",
                        report.Items.Length,
                        name,
                        plugin.Key,
                        report.Items.Count(x =>
                            x.Outcome is PluginContentOutcome.Given or PluginContentOutcome.Updated
                        )
                    );
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(
                        ex,
                        "Retrying the {Section} of the plugin {PluginKey} that waited failed",
                        name,
                        plugin.Key
                    );
                }
            }
        }
    }

    /// <summary>
    /// What the ledger holds of the plugin: each item under what it last became, and the version
    /// whose content was last installed.
    /// </summary>
    public async Task<PluginContentReport> LedgerAsync(string pluginKey, CancellationToken ct)
    {
        var known = await ledger.LoadAsync(pluginKey, ct).ConfigureAwait(false);
        var version = await ledger.VersionAsync(pluginKey, ct).ConfigureAwait(false);

        return new PluginContentReport(
            pluginKey,
            version,
            [
                .. InOrder(known.Keys)
                    .Select(name => new PluginContentSectionReport(
                        name,
                        Find(name)?.Title ?? name,
                        [
                            .. known[name]
                                .Select(x => new PluginContentItemReport(
                                    x.Key,
                                    PluginContentRules.OutcomeOf(x.Value.State),
                                    x.Value.TargetId,
                                    x.Value.Missing,
                                    x.Value.Reason
                                )),
                        ],
                        [],
                        null
                    )),
            ]
        )
        {
            RoomOwner = await ledger.RoomOwnerAsync(pluginKey, ct).ConfigureAwait(false),
        };
    }

    /// <summary>
    /// The hotel's rows <paramref name="selections"/> name, as the files of a new plugin: each by
    /// its path from the plugin's root. Throws <see cref="ArgumentException"/> for a section this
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
                    $"There is no content section called {selection.Section}.",
                    nameof(selections)
                );

            if (!chosen.Add(section.Name))
                throw new ArgumentException(
                    $"{section.Title} are chosen twice.",
                    nameof(selections)
                );

            if (!section.Listed && selection.Keys is null)
                throw new ArgumentException(
                    $"{section.Title} are chosen one by one.",
                    nameof(selections)
                );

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
                throw new ArgumentException(
                    $"{section.Title}: the hotel has no {absent}.",
                    nameof(selections)
                );

            if (rows.IsEmpty)
                continue;

            foreach (
                var (path, bytes) in await section.WritePackAsync(rows, ct).ConfigureAwait(false)
            )
                files[$"{FOLDER}/{path}"] = bytes;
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

    private async Task<PluginContentReport> RunAsync(
        string pluginKey,
        string pluginFolder,
        string version,
        PluginContentOptions options,
        bool dryRun,
        CancellationToken ct
    )
    {
        var present = SectionsIn(pluginFolder);

        if (present.IsEmpty)
            return new PluginContentReport(pluginKey, version, []);

        var folder = Path.Combine(pluginFolder, FOLDER);
        var known = await ledger.LoadAsync(pluginKey, ct).ConfigureAwait(false);
        var reports = ImmutableArray.CreateBuilder<PluginContentSectionReport>();
        // Whose the plugin's rooms become is said once and holds from then on: for a room that
        // waits, and for one a later version adds.
        var remembered = await ledger.RoomOwnerAsync(pluginKey, ct).ConfigureAwait(false);
        var roomOwner = options.RoomOwner is { } asked
            ? asked.Trim() is { Length: > 0 } player
                ? player
                : null
            : remembered;

        options = options with { RoomOwner = roomOwner };

        // Before the sections: a room of this install may be left waiting.
        if (!dryRun && roomOwner != remembered)
            await ledger.SetRoomOwnerAsync(pluginKey, roomOwner, ct).ConfigureAwait(false);

        var failed = false;
        // A plan writes nothing, so what its earlier sections would give is not in the hotel
        // for a later one to find: it is kept here, by the names a later item may wait for.
        var coming = dryRun ? new HashSet<string>(StringComparer.Ordinal) : null;

        foreach (var name in InOrder(present))
        {
            if (Find(name) is not { } section)
            {
                reports.Add(
                    new PluginContentSectionReport(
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
                reports.Add(
                    await RunAsync(
                            pluginKey,
                            section,
                            folder,
                            known.GetValueOrDefault(name) ?? [],
                            options,
                            dryRun,
                            ct,
                            coming: coming
                        )
                        .ConfigureAwait(false)
                );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(
                    ex,
                    "Installing the {Section} of the plugin {PluginKey} failed",
                    name,
                    pluginKey
                );

                failed = true;
                reports.Add(
                    new PluginContentSectionReport(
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
            await ledger.SetVersionAsync(pluginKey, version, ct).ConfigureAwait(false);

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
                        .InstalledAsync(new ContentActor(pluginKey, options.Actor), options, ct)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(
                        ex,
                        "Finishing the {Section} of the plugin {PluginKey} failed",
                        report.Section,
                        pluginKey
                    );

                    reports[i] = report with
                    {
                        Error = $"Its rows are in the hotel, but it could not finish: {ex.Message}",
                    };
                }
            }

        return new PluginContentReport(pluginKey, version, reports.ToImmutable())
        {
            RoomOwner = roomOwner,
        };
    }

    /// <summary>Whether an install added, changed or deleted a row of the section.</summary>
    private static bool ChangedRows(PluginContentSectionReport report) =>
        report.Items.Any(x =>
            x.Outcome
                is PluginContentOutcome.Given
                    or PluginContentOutcome.Updated
                    or PluginContentOutcome.Pruned
        );

    private async Task<PluginContentSectionReport> RunAsync(
        string pluginKey,
        IContentSection section,
        string folder,
        Dictionary<string, LedgerItem> known,
        PluginContentOptions options,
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
            return new PluginContentSectionReport(
                section.Name,
                section.Title,
                [],
                pack.Faults,
                null
            );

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

        ContentDecision Decide(ContentItem item, bool missing)
        {
            var entry = known.GetValueOrDefault(item.Key);

            return PluginContentRules.Decide(
                item,
                entry,
                GivenRowOf(entry) is { } id ? byTarget.GetValueOrDefault(id) : null,
                byKey.GetValueOrDefault(item.Key),
                missing,
                options.Overwrite,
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
            ContentDecision Decision,
            ImmutableArray<string> Missing
        )>(pack.Items.Length);

        // The items of a plan whose every missing name an earlier section of the plugin brings.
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
                            new ContentActor(pluginKey, options.Actor),
                            dryRun,
                            options
                        )
                        {
                            Folder = folder,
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
        var items = ImmutableArray.CreateBuilder<PluginContentItemReport>(decided.Count);
        var next = new Dictionary<string, LedgerItem>(StringComparer.Ordinal);

        foreach (var (item, entry, decision, missing) in decided)
        {
            var answer = decision.Write ? written.GetValueOrDefault(item.Key) : null;
            var (report, kept) = PluginContentRules.Settle(
                item,
                entry,
                decision,
                missing,
                answer,
                answer?.TargetId is { } id ? stored.GetValueOrDefault(id) : null,
                section
            );

            items.Add(report);
            next[item.Key] = kept;

            if (report.Outcome != PluginContentOutcome.Given)
                continue;

            var brings = section.Brings(item);

            coming?.UnionWith(brings);

            // What is given may be what an item of a later section, or of another plugin,
            // waited for: it is retried once this install or retry ends.
            if (!dryRun)
                foreach (var name in brings)
                    _arrived.Enqueue(name);
        }

        if (!dryRun)
            await ledger.SaveAsync(pluginKey, section.Name, next, after).ConfigureAwait(false);

        // Only a whole read tells what the pack no longer has: a retry is of some items, and
        // an item that can't be read may be one the ledger knows.
        if (only is null && section.Prunes && pack.Faults.IsEmpty)
            items.AddRange(
                await DroppedAsync(pluginKey, section, known, next, options, dryRun, after)
                    .ConfigureAwait(false)
            );

        return new PluginContentSectionReport(
            section.Name,
            section.Title,
            items.ToImmutable(),
            pack.Faults,
            null
        );
    }

    /// <summary>
    /// What becomes of the rows the plugin added to a section that prunes, whose items its pack
    /// no longer has (<paramref name="packed"/> is what it has). Each is named as dropped; when
    /// the install prunes, one still as given is deleted through the section and forgotten,
    /// and one staff changed, or that the section won't take back, stays and says why. A row
    /// the hotel had already is never the plugin's to delete.
    /// </summary>
    private async Task<ImmutableArray<PluginContentItemReport>> DroppedAsync(
        string pluginKey,
        IContentSection section,
        Dictionary<string, LedgerItem> known,
        Dictionary<string, LedgerItem> packed,
        PluginContentOptions options,
        bool dryRun,
        CancellationToken ct
    )
    {
        var gone = known
            .Where(x =>
                !packed.ContainsKey(x.Key)
                && x.Value is { State: PluginContentState.Given, TargetId: not null }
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

        var reports = ImmutableArray.CreateBuilder<PluginContentItemReport>(gone.Count);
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
                        PluginContentOutcome.Dropped,
                        row.TargetId,
                        [],
                        PluginContentRules.DROPPED
                    )
                );
            else if (
                section.Updates
                && PluginContentRules.HashOf(section, row.Value) != entry.GivenHash
            )
                reports.Add(
                    new(
                        key,
                        PluginContentOutcome.Kept,
                        row.TargetId,
                        [],
                        PluginContentRules.DROPPED_CHANGED
                    )
                );
            else
                leaving.Add((key, row));
        }

        if (leaving.Count > 0)
        {
            var answers = await section
                .RemoveAsync(
                    [.. leaving.Select(x => x.Row)],
                    new ContentActor(pluginKey, options.Actor),
                    dryRun,
                    ct
                )
                .ConfigureAwait(false);

            foreach (var ((key, row), answer) in leaving.Zip(answers))
                if (answer.Refusal is { } refusal)
                    reports.Add(
                        new(
                            key,
                            PluginContentOutcome.Kept,
                            row.TargetId,
                            [],
                            $"{PluginContentRules.DROPPED_KEPT} {refusal}"
                        )
                    );
                else
                {
                    reports.Add(new(key, PluginContentOutcome.Pruned, null, [], null));
                    forgotten.Add(key);
                }
        }

        if (!dryRun)
            await ledger.DropAsync(pluginKey, section.Name, forgotten, ct).ConfigureAwait(false);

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

    /// <summary>The hotel's row the ledger says the plugin gave or adopted; null when it says none.</summary>
    private static string? GivenRowOf(LedgerItem? entry) =>
        entry is { State: PluginContentState.Given or PluginContentState.Adopted }
            ? entry.TargetId
            : null;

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
