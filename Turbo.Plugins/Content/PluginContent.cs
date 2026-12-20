using System;
using System.Collections.Frozen;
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
/// (<see cref="PluginAdministration"/>), never as a plugin loads or the server starts.
/// </summary>
internal sealed class PluginContent(
    IServiceProvider host,
    PluginContentLedger ledger,
    ILogger<PluginContent> logger
)
{
    /// <summary>The folder of a plugin that holds its content.</summary>
    public const string FOLDER = "content";

    private const string FILE_TYPE = ".json";

    /// <summary>Folders of <see cref="FOLDER"/> that hold the sections' files, and are no section.</summary>
    private static readonly FrozenSet<string> SHARED = new[] { "files", "bundles" }.ToFrozenSet(
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>
    /// The sections, in install order. Asked for when first needed: a section stands on its
    /// domain's services, which are not all there while the plugin system is being put together.
    /// </summary>
    private readonly Lazy<ImmutableArray<IContentSection>> _sections = new(() =>
        Ordered(host.GetServices<IContentSection>())
    );

    public ImmutableArray<ContentSectionInfo> Sections =>
        [
            .. _sections.Value.Select(x => new ContentSectionInfo(
                x.Name,
                x.Title,
                x.InstallNode,
                x.ExportNode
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
                .Where(name => !name.StartsWith('.') && !SHARED.Contains(name))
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
    ) => RunAsync(pluginKey, pluginFolder, version, options, dryRun: false, ct);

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
        );
    }

    /// <summary>
    /// The hotel's rows <paramref name="selections"/> name, as the files of a new plugin: each by
    /// its path from the plugin's root. Throws <see cref="ArgumentException"/> for a section this
    /// server has not, one chosen twice, or a key the section has no row under.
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

            var rows = await section
                .ReadAsync(selection.Keys is { } keys ? new ContentLookup(keys, []) : null, ct)
                .ConfigureAwait(false);

            if (
                selection.Keys is { } asked
                && asked.Except(rows.Select(x => x.Key), StringComparer.Ordinal).FirstOrDefault()
                    is { } absent
            )
                throw new ArgumentException(
                    $"{section.Title}: the hotel has no {absent}.",
                    nameof(selections)
                );

            if (rows.IsEmpty)
                continue;

            foreach (var (path, bytes) in section.WritePack(rows))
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
        var actor = new ContentActor(pluginKey, options.Actor);
        var reports = ImmutableArray.CreateBuilder<PluginContentSectionReport>();
        var failed = false;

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
                            actor,
                            options.Overwrite,
                            dryRun,
                            ct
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

        return new PluginContentReport(pluginKey, version, reports.ToImmutable());
    }

    private async Task<PluginContentSectionReport> RunAsync(
        string pluginKey,
        IContentSection section,
        string folder,
        Dictionary<string, LedgerItem> known,
        ContentActor actor,
        bool overwrite,
        bool dryRun,
        CancellationToken ct
    )
    {
        var pack = await section.ReadPackAsync(folder, ct).ConfigureAwait(false);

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

        var lacking = await section.MissingAsync(pack.Items, ct).ConfigureAwait(false);
        var decided = new List<(
            ContentItem Item,
            LedgerItem? Ledger,
            ContentDecision Decision,
            ImmutableArray<string> Missing
        )>(pack.Items.Length);

        foreach (var item in pack.Items)
        {
            var entry = known.GetValueOrDefault(item.Key);
            var missing =
                lacking.TryGetValue(item.Key, out var names) && !names.IsDefault ? names : [];

            decided.Add(
                (
                    item,
                    entry,
                    PluginContentRules.Decide(
                        item,
                        entry,
                        GivenRowOf(entry) is { } id ? byTarget.GetValueOrDefault(id) : null,
                        byKey.GetValueOrDefault(item.Key),
                        !missing.IsEmpty,
                        overwrite
                    ),
                    missing
                )
            );
        }

        ImmutableArray<ContentWrite> writes =
        [
            .. decided
                .Where(x => x.Decision.Write)
                .Select(x => new ContentWrite(x.Item.Key, x.Item.Value, x.Decision.TargetId)),
        ];
        var written = new Dictionary<string, ContentWritten>(StringComparer.Ordinal);

        if (!writes.IsEmpty)
            foreach (
                var answer in await section
                    .WriteAsync(new ContentBatch(writes, actor, dryRun), ct)
                    .ConfigureAwait(false)
            )
                written.TryAdd(answer.Key, answer);

        var stored = dryRun
            ? []
            : await StoredAsync(section, written.Values, ct).ConfigureAwait(false);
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
                answer?.TargetId is { } id ? stored.GetValueOrDefault(id) : null
            );

            items.Add(report);
            next[item.Key] = kept;
        }

        if (!dryRun)
            await ledger.SaveAsync(pluginKey, section.Name, next, ct).ConfigureAwait(false);

        return new PluginContentSectionReport(
            section.Name,
            section.Title,
            items.MoveToImmutable(),
            pack.Faults,
            null
        );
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
