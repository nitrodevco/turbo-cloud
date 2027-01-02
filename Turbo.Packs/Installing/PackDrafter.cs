using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Packs;

namespace Turbo.Packs.Installing;

/// <summary>
/// Gathers the rows of one new pack (<see cref="PackDraft"/>): those staff chose, then those of
/// the hotel's own that they use (<see cref="IContentSection.UsesAsync"/>), then what those use,
/// until nothing new turns up. Used for one pack and dropped.
/// </summary>
internal sealed class PackDrafter(ImmutableArray<IContentSection> sections)
{
    private readonly Dictionary<string, Draft> _drafts = new(StringComparer.Ordinal);

    /// <summary>What the rows name that is not the hotel's own.</summary>
    private readonly HashSet<string> _named = new(StringComparer.OrdinalIgnoreCase);

    public async Task<PackDraft> DraftAsync(
        ImmutableArray<ContentSelection> selections,
        CancellationToken ct
    )
    {
        var added = new Queue<(Draft Draft, ImmutableArray<ContentRow> Rows)>();

        foreach (var selection in selections)
        {
            var draft = DraftOf(selection.Section)
                ?? throw new ArgumentException(
                    $"There is no content section called {selection.Section}."
                );

            if (draft.Chosen)
                throw new ArgumentException($"{draft.Section.Title} are chosen twice.");

            draft.Chosen = true;
            added.Enqueue(
                (
                    draft,
                    draft.Add(await ChosenAsync(draft.Section, selection, ct).ConfigureAwait(false))
                )
            );
        }

        while (added.TryDequeue(out var next))
            foreach (
                var (draft, rows) in await UsedAsync(next.Draft, next.Rows, ct)
                    .ConfigureAwait(false)
            )
                added.Enqueue((draft, rows));

        return new PackDraft(
            [
                .. sections
                    .Select(x => _drafts.GetValueOrDefault(x.Name))
                    .OfType<Draft>()
                    .Where(x => x.Rows.Count > 0)
                    .Select(x => new PackDraftSection(
                        PackInstaller.InfoOf(x.Section),
                        [.. x.Rows]
                    )),
            ],
            [.. _named.Order(StringComparer.OrdinalIgnoreCase)]
        );
    }

    /// <summary>The rows a selection names. Throws <see cref="ArgumentException"/> for one the hotel has not.</summary>
    private static async Task<ImmutableArray<ContentRow>> ChosenAsync(
        IContentSection section,
        ContentSelection selection,
        CancellationToken ct
    )
    {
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

        return
            selection.Keys is { } asked
            && asked
                .Except(
                    rows.Select(x => section.Listed ? x.Key : x.TargetId),
                    StringComparer.Ordinal
                )
                .FirstOrDefault()
                is { } absent
            ? throw new ArgumentException($"{section.Title}: the hotel has no {absent}.")
            : rows;
    }

    /// <summary>Adds what the rows of a section use, and answers the rows that are new.</summary>
    private async Task<List<(Draft Draft, ImmutableArray<ContentRow> Rows)>> UsedAsync(
        Draft from,
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    )
    {
        var added = new List<(Draft, ImmutableArray<ContentRow>)>();

        if (rows.IsEmpty)
            return added;

        var uses = await from.Section.UsesAsync(rows, ct).ConfigureAwait(false);

        foreach (var row in rows)
        foreach (var use in uses.GetValueOrDefault(row.Key, []))
        {
            var held = false;

            foreach (var (section, key) in use.Rows)
            {
                if (DraftOf(section) is not { } draft)
                    continue;

                if (draft.Holds(key))
                    held = true;
                else if (await draft.OwnAsync(key, ct).ConfigureAwait(false) is { } own)
                {
                    held = true;
                    added.Add((draft, draft.Add([own], from.NameOf(row))));
                }
                else
                    held |= draft.HoldsInAnyCase(key);
            }

            if (!held && use.Name is { } name)
                _named.Add(name);
        }

        return added;
    }

    private Draft? DraftOf(string name)
    {
        if (_drafts.TryGetValue(name, out var known))
            return known;

        return
            sections.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.Ordinal))
                is { } section
            ? _drafts[name] = new Draft(section)
            : null;
    }

    /// <summary>
    /// What one section has in the pack. A key is found as it is written, and failing that
    /// whatever its case: a name in braces is in small letters whatever the row's own.
    /// </summary>
    private sealed class Draft(IContentSection section)
    {
        private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
        private readonly HashSet<string> _anyCase = new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, ContentRow>? _own;
        private Dictionary<string, ContentRow>? _ownAnyCase;

        public IContentSection Section => section;

        /// <summary>Whether staff chose rows of it.</summary>
        public bool Chosen { get; set; }

        public List<PackDraftRow> Rows { get; } = [];

        public bool Holds(string key) => _keys.Contains(key);

        public bool HoldsInAnyCase(string key) => _anyCase.Contains(key);

        /// <summary>Puts the rows in the pack and answers those that were not; of two under one key, the first.</summary>
        public ImmutableArray<ContentRow> Add(ImmutableArray<ContentRow> rows, string? @for = null)
        {
            var added = ImmutableArray.CreateBuilder<ContentRow>(rows.Length);

            foreach (var row in rows)
            {
                if (!_keys.Add(row.Key))
                    continue;

                _anyCase.Add(row.Key);
                Rows.Add(new PackDraftRow(row, section.LabelOf(row), @for));
                added.Add(row);
            }

            return added.ToImmutable();
        }

        /// <summary>The hotel's own row under a key; null for one that is not its own, or of a section that lists none.</summary>
        public async Task<ContentRow?> OwnAsync(string key, CancellationToken ct)
        {
            if (!section.Listed)
                return null;

            if (_own is null || _ownAnyCase is null)
            {
                _own = new(StringComparer.Ordinal);
                _ownAnyCase = new(StringComparer.OrdinalIgnoreCase);

                foreach (var row in await section.OwnAsync(ct).ConfigureAwait(false))
                {
                    _own.TryAdd(row.Key, row);
                    _ownAnyCase.TryAdd(row.Key, row);
                }
            }

            return _own.GetValueOrDefault(key) ?? _ownAnyCase.GetValueOrDefault(key);
        }

        /// <summary>What staff know a row as: what it is called, or its key.</summary>
        public string NameOf(ContentRow row) =>
            section.LabelOf(row).Name is { Length: > 0 } name ? name : row.Key;
    }
}
