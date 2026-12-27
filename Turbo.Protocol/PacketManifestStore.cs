using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Protocol;
using Turbo.Primitives.Networking.Enums;
using Turbo.Primitives.Networking.Protocol;

namespace Turbo.Protocol;

/// <summary>The hotel's packet manifests in its database (<c>packet_manifests</c>), as JSON.</summary>
internal sealed class PacketManifestStore(IDbContextFactory<TurboDbContext> dbCtxFactory)
    : IPacketManifestStore
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory = dbCtxFactory;

    public async Task<StoredPacketManifest?> ReadAsync(
        PacketManifestSlot slot,
        CancellationToken ct
    )
    {
        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var row = await dbCtx
            .PacketManifests.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Slot == slot, ct)
            .ConfigureAwait(false);

        if (row is null)
            return null;

        // An unreadable row is not "no row": drawing new ids over a hotel's own would cut off
        // every client built with them. Starting stops here until someone has looked at it.
        try
        {
            return new StoredPacketManifest(
                JsonSerializer.Deserialize<PacketManifest>(row.Manifest, PacketIdMap.JSON)
                    ?? throw new JsonException("The manifest is null."),
                row.KeyPair
            );
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"The {slot} row of packet_manifests does not read as a packet manifest. "
                    + "Restore it from a backup, or delete the row to go back to the default ids.",
                ex
            );
        }
    }

    public async Task WriteAsync(
        PacketManifestSlot slot,
        StoredPacketManifest manifest,
        CancellationToken ct
    )
    {
        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var json = JsonSerializer.Serialize(manifest.Manifest, PacketIdMap.JSON);
        var row = await dbCtx
            .PacketManifests.FirstOrDefaultAsync(x => x.Slot == slot, ct)
            .ConfigureAwait(false);

        if (row is null)
        {
            dbCtx.PacketManifests.Add(
                new PacketManifestEntity
                {
                    Slot = slot,
                    Revision = manifest.Manifest.Revision,
                    Manifest = json,
                    KeyPair = manifest.KeyPair,
                }
            );
        }
        else
        {
            row.Revision = manifest.Manifest.Revision;
            row.Manifest = json;
            row.KeyPair = manifest.KeyPair;
        }

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(PacketManifestSlot slot, CancellationToken ct)
    {
        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var row = await dbCtx
            .PacketManifests.FirstOrDefaultAsync(x => x.Slot == slot, ct)
            .ConfigureAwait(false);

        if (row is null)
            return false;

        dbCtx.PacketManifests.Remove(row);
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        return true;
    }

    public async Task<bool> PromotePendingAsync(CancellationToken ct)
    {
        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx.PacketManifests.ToListAsync(ct).ConfigureAwait(false);
        var pending = rows.FirstOrDefault(x => x.Slot == PacketManifestSlot.Pending);

        if (pending is null)
            return false;

        var current = rows.FirstOrDefault(x => x.Slot == PacketManifestSlot.Current);

        // Tracked, and saved once: the hotel never has the new ids in both slots or in neither.
        if (current is null)
        {
            dbCtx.PacketManifests.Add(
                new PacketManifestEntity
                {
                    Slot = PacketManifestSlot.Current,
                    Revision = pending.Revision,
                    Manifest = pending.Manifest,
                    KeyPair = pending.KeyPair,
                }
            );
        }
        else
        {
            current.Revision = pending.Revision;
            current.Manifest = pending.Manifest;
            current.KeyPair = pending.KeyPair;
        }

        dbCtx.PacketManifests.Remove(pending);
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        return true;
    }
}
