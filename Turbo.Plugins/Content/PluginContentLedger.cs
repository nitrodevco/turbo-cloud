using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Plugins;
using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Plugins.Content;

/// <summary>
/// The ledger of what plugins' content gave the hotel (<c>plugin_content_items</c>) and the
/// version of each plugin whose content was last installed (<c>plugin_content</c>). Item keys
/// are compared exactly, as the table's collation keeps them.
/// </summary>
internal sealed class PluginContentLedger(IDbContextFactory<TurboDbContext> dbCtxFactory)
{
    /// <summary>
    /// What the ledger holds of one section, for every plugin: the items by key, each with its
    /// state, a plugin after another by key.
    /// </summary>
    public async Task<
        List<(string PluginKey, Dictionary<string, PluginContentState> Items)>
    > SectionAsync(string section, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var rows = await db
            .PluginContentItems.AsNoTracking()
            .Where(x => x.Section == section)
            .Select(x => new
            {
                x.PluginKey,
                x.ItemKey,
                x.State,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. rows.GroupBy(x => x.PluginKey, StringComparer.Ordinal)
                .OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x =>
                    (
                        x.Key,
                        x.ToDictionary(row => row.ItemKey, row => row.State, StringComparer.Ordinal)
                    )
                ),
        ];
    }

    /// <summary>Every item that names something the hotel lacked when it was last looked at.</summary>
    public async Task<
        List<(string PluginKey, string Section, string ItemKey, ImmutableArray<string> Missing)>
    > LackingAsync(CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var rows = await db
            .PluginContentItems.AsNoTracking()
            .Where(x => x.Missing != null)
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. rows.Where(x => x.Missing is { Count: > 0 })
                .Select(x => (x.PluginKey, x.Section, x.ItemKey, x.Missing!.ToImmutableArray())),
        ];
    }

    /// <summary>Everything the ledger holds of the plugin: section, then item key.</summary>
    public async Task<Dictionary<string, Dictionary<string, LedgerItem>>> LoadAsync(
        string pluginKey,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var rows = await db
            .PluginContentItems.AsNoTracking()
            .Where(x => x.PluginKey == pluginKey)
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return rows.GroupBy(x => x.Section, StringComparer.Ordinal)
            .ToDictionary(
                x => x.Key,
                x =>
                    x.ToDictionary(
                        row => row.ItemKey,
                        row => new LedgerItem(
                            row.State,
                            row.GivenHash,
                            row.TargetId,
                            [.. row.Missing ?? []],
                            row.Reason
                        ),
                        StringComparer.Ordinal
                    ),
                StringComparer.Ordinal
            );
    }

    /// <summary>Records what became of these items of one section, over what was kept of them.</summary>
    public async Task SaveAsync(
        string pluginKey,
        string section,
        IReadOnlyDictionary<string, LedgerItem> items,
        CancellationToken ct
    )
    {
        if (items.Count == 0)
            return;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var rows = (
            await db
                .PluginContentItems.Where(x => x.PluginKey == pluginKey && x.Section == section)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToDictionary(x => x.ItemKey, StringComparer.Ordinal);

        foreach (var (key, item) in items)
        {
            if (!rows.TryGetValue(key, out var row))
            {
                row = new PluginContentItemEntity
                {
                    PluginKey = pluginKey,
                    Section = section,
                    ItemKey = key,
                    State = item.State,
                };
                db.PluginContentItems.Add(row);
            }

            row.State = item.State;
            row.GivenHash = item.GivenHash;
            row.TargetId = item.TargetId;
            row.Missing = item.Missing.IsDefaultOrEmpty ? null : [.. item.Missing];
            row.Reason = item.Reason;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>The version of the plugin whose content was last installed; null when none was.</summary>
    public async Task<string?> VersionAsync(string pluginKey, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .PluginContent.AsNoTracking()
            .Where(x => x.PluginKey == pluginKey)
            .Select(x => x.Version)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task SetVersionAsync(string pluginKey, string version, CancellationToken ct)
    {
        if (version.Length > PluginContentEntity.VERSION_MAX_LENGTH)
            version = version[..PluginContentEntity.VERSION_MAX_LENGTH];

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var row = await db
            .PluginContent.FirstOrDefaultAsync(x => x.PluginKey == pluginKey, ct)
            .ConfigureAwait(false);

        if (row is null)
            db.PluginContent.Add(
                new PluginContentEntity { PluginKey = pluginKey, Version = version }
            );
        else
            row.Version = version;

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Forgets the plugin: what it gave is the hotel's own from here on.</summary>
    public async Task ForgetAsync(string pluginKey, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        // Both or neither: items without a version would read as content never installed.
        var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using var transactionScope = transaction.ConfigureAwait(false);

        await db
            .PluginContentItems.Where(x => x.PluginKey == pluginKey)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);
        await db
            .PluginContent.Where(x => x.PluginKey == pluginKey)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
    }
}
