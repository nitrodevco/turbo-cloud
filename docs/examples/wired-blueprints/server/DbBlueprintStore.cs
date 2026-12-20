using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace WiredBlueprints;

/// <summary>
/// Blueprints in the plugin's own table. The store lives as long as the plugin and the context
/// is scoped, so each call opens a scope of its own (docs/database.md).
/// </summary>
public sealed class DbBlueprintStore(IServiceScopeFactory scopes) : IBlueprintStore
{
    public async Task<IReadOnlyList<BlueprintGraph>> InAsync(int roomId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BlueprintDb>();
        var rows = await db
            .Blueprints.AsNoTracking()
            .Where(x => x.RoomId == roomId)
            .OrderBy(x => x.Id)
            .Select(x => x.Json)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return [.. rows.Select(BlueprintJson.Read).OfType<BlueprintGraph>()];
    }

    public async Task<BlueprintGraph?> FindAsync(int roomId, string id, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BlueprintDb>();
        var json = await db
            .Blueprints.AsNoTracking()
            .Where(x => x.RoomId == roomId && x.BlueprintId == id)
            .Select(x => x.Json)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        return json is null ? null : BlueprintJson.Read(json);
    }

    public async Task SaveAsync(int roomId, BlueprintGraph graph, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BlueprintDb>();
        var row = await db
            .Blueprints.FirstOrDefaultAsync(
                x => x.RoomId == roomId && x.BlueprintId == graph.Id,
                ct
            )
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new BlueprintRow { RoomId = roomId, BlueprintId = graph.Id };
            db.Blueprints.Add(row);
        }

        row.Name = graph.Name;
        row.Json = BlueprintJson.Write(graph);

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task RemoveAsync(int roomId, string id, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BlueprintDb>();

        await db
            .Blueprints.Where(x => x.RoomId == roomId && x.BlueprintId == id)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);
    }
}
