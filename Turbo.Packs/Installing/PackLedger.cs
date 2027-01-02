using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Packs;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;

namespace Turbo.Packs.Installing;

/// <summary>
/// The ledger of what packs gave the hotel (<c>content_pack_items</c>), and the packs themselves:
/// what each is, the version whose install last came to its end and whose its rooms become
/// (<c>content_packs</c>). Item keys are compared exactly, as the table's collation keeps them.
/// </summary>
internal sealed class PackLedger(IDbContextFactory<TurboDbContext> dbCtxFactory, TimeProvider time)
{
    /// <summary>
    /// What the ledger holds of one section, for every pack: the items by key, each with its
    /// state, a pack after another by key.
    /// </summary>
    public async Task<List<(string PackKey, Dictionary<string, PackItemState> Items)>> SectionAsync(
        string section,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var rows = await db
            .ContentPackItems.AsNoTracking()
            .Where(x => x.Section == section)
            .Select(x => new
            {
                x.PackKey,
                x.ItemKey,
                x.State,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. rows.GroupBy(x => x.PackKey, StringComparer.Ordinal)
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
        List<(string PackKey, string Section, string ItemKey, ImmutableArray<string> Missing)>
    > LackingAsync(CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var rows = await db
            .ContentPackItems.AsNoTracking()
            .Where(x => x.Missing != null)
            .OrderBy(x => x.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. rows.Where(x => x.Missing is { Count: > 0 })
                .Select(x => (x.PackKey, x.Section, x.ItemKey, x.Missing!.ToImmutableArray())),
        ];
    }

    /// <summary>Everything the ledger holds of the pack: section, then item key.</summary>
    public async Task<Dictionary<string, Dictionary<string, LedgerItem>>> LoadAsync(
        string packKey,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var rows = await db
            .ContentPackItems.AsNoTracking()
            .Where(x => x.PackKey == packKey)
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
        string packKey,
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
                .ContentPackItems.Where(x => x.PackKey == packKey && x.Section == section)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToDictionary(x => x.ItemKey, StringComparer.Ordinal);

        foreach (var (key, item) in items)
        {
            if (!rows.TryGetValue(key, out var row))
            {
                row = new ContentPackItemEntity
                {
                    PackKey = packKey,
                    Section = section,
                    ItemKey = key,
                    State = item.State,
                };
                db.ContentPackItems.Add(row);
            }

            row.State = item.State;
            row.GivenHash = item.GivenHash;
            row.TargetId = item.TargetId;
            row.Missing = item.Missing.IsDefaultOrEmpty ? null : [.. item.Missing];
            row.Reason = item.Reason;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Forgets these items of one section: their rows are gone, or the hotel's own from here on.</summary>
    public async Task DropAsync(
        string packKey,
        string section,
        IReadOnlyCollection<string> keys,
        CancellationToken ct
    )
    {
        if (keys.Count == 0)
            return;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        await db
            .ContentPackItems.Where(x =>
                x.PackKey == packKey && x.Section == section && keys.Contains(x.ItemKey)
            )
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The packs the hotel has, or only <paramref name="packKey"/>'s, by name: each with the
    /// version whose install last came to its end, how many of its items are in each state and
    /// whose its rooms become.
    /// </summary>
    public async Task<
        List<(
            PackManifest Manifest,
            string? InstalledVersion,
            string? RoomOwner,
            DateTime InstalledAt,
            ImmutableDictionary<PackItemState, int> Counts
        )>
    > PacksAsync(string? packKey, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var packs = await db
            .ContentPacks.AsNoTracking()
            .Where(x => packKey == null || x.PackKey == packKey)
            .OrderBy(x => x.Name)
            .ThenBy(x => x.PackKey)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var counts = await db
            .ContentPackItems.AsNoTracking()
            .Where(x => packKey == null || x.PackKey == packKey)
            .GroupBy(x => new { x.PackKey, x.State })
            .Select(x => new
            {
                x.Key.PackKey,
                x.Key.State,
                Count = x.Count(),
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. packs.Select(pack =>
                (
                    new PackManifest(pack.PackKey, pack.Name, pack.Version, pack.Author),
                    pack.InstalledVersion,
                    pack.RoomOwner,
                    pack.InstalledAt,
                    counts
                        .Where(x => x.PackKey == pack.PackKey)
                        .ToImmutableDictionary(x => x.State, x => x.Count)
                )
            ),
        ];
    }

    /// <summary>
    /// The player staff named for the pack's rooms; null when they named none, and the rooms
    /// are the hotel's owner's.
    /// </summary>
    public async Task<string?> RoomOwnerAsync(string packKey, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .ContentPacks.AsNoTracking()
            .Where(x => x.PackKey == packKey)
            .Select(x => x.RoomOwner)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Records that the server keeps this pack's files and is installing it, for the player its
    /// rooms become (null: the hotel's owner): before any of it is written, since a room of a
    /// first install may be left waiting.
    /// </summary>
    public async Task ArriveAsync(PackManifest manifest, string? roomOwner, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var row = await db
            .ContentPacks.FirstOrDefaultAsync(x => x.PackKey == manifest.Key, ct)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new ContentPackEntity
            {
                PackKey = manifest.Key,
                Name = manifest.Name,
                Version = manifest.Version,
                Author = manifest.Author,
            };
            db.ContentPacks.Add(row);
        }

        row.Name = manifest.Name;
        row.Version = manifest.Version;
        row.Author = manifest.Author;
        row.RoomOwner = roomOwner;
        row.InstalledAt = time.GetUtcNow().UtcDateTime;

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Records that the install of this version of the pack came to its end, no section having failed.</summary>
    public async Task InstalledAsync(PackManifest manifest, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var row = await db
            .ContentPacks.FirstAsync(x => x.PackKey == manifest.Key, ct)
            .ConfigureAwait(false);

        row.InstalledVersion = manifest.Version;

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
