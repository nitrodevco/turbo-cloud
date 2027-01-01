using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Backups;
using Turbo.Database.Context;
using Turbo.Database.Entities;
using Turbo.Primitives.Gamedata;

namespace Turbo.Gamedata.Files;

/// <summary>
/// What a build of a file was made from, as a hash kept with it
/// (<see cref="Database.Entities.Gamedata.GamedataBuildEntity.MadeFrom"/>), which a server started
/// again works out the same while nothing changed: it then serves the build there is rather than
/// reading a whole table to make the same one.
/// </summary>
internal static class BuildOrigin
{
    /// <summary>
    /// The code that reads the rows and writes the files: a server updated to another version may
    /// write another file from the same rows, so it builds each once more.
    /// </summary>
    private static readonly string CODE = string.Join(
        ' ',
        new[] { typeof(BuildOrigin), typeof(TurboDbContext), typeof(GamedataFiles) }.Select(x =>
            x.Module.ModuleVersionId
        )
    );

    /// <summary>
    /// The origin of a file made from the table of <typeparamref name="T"/> as it is now, or null
    /// when the database can't say what the table holds. Work it out before reading the rows: a
    /// change made in between then leaves the build under an origin that is never asked for again.
    /// </summary>
    /// <param name="stamp">Where the table stands (<see cref="RowsStamp"/>).</param>
    /// <param name="besides">What the file is made from besides the table, in an order of its own.</param>
    public static Task<string?> OfAsync<T>(
        TurboDbContext dbCtx,
        object? stamp,
        object? besides,
        CancellationToken ct
    )
        where T : TurboEntity => OfAsync(dbCtx, [typeof(T)], stamp, besides, ct);

    /// <summary>As the other, of a file made from the tables of several entities.</summary>
    public static async Task<string?> OfAsync(
        TurboDbContext dbCtx,
        IReadOnlyCollection<Type> entities,
        object? stamp,
        object? besides,
        CancellationToken ct
    )
    {
        if (await ChecksumsAsync(dbCtx, entities, ct).ConfigureAwait(false) is not { } checksums)
            return null;

        return GamedataBytes.Hash(
            Encoding.UTF8.GetBytes(
                $"{CODE}\n{stamp}\n{checksums}\n{JsonSerializer.Serialize(besides)}"
            )
        );
    }

    /// <summary>
    /// What the tables hold, as the database sums each up without sending a row, or null when it
    /// can't for one of them. A stamp alone does not see a row changed by hand or by an import
    /// while the server was stopped, which a restart is expected to pick up.
    /// </summary>
    private static async Task<string?> ChecksumsAsync(
        TurboDbContext dbCtx,
        IReadOnlyCollection<Type> entities,
        CancellationToken ct
    )
    {
        var tables = string.Join(
            ", ",
            entities.Select(x =>
                DatabaseDump.Quote(dbCtx.Model.FindEntityType(x)!.GetTableName()!, sqlite: false)
            )
        );
        var found = await dbCtx
#pragma warning disable EF1002 // A table name cannot be a parameter; it is the model's own, quoted.
            .Database.SqlQueryRaw<TableChecksum>($"CHECKSUM TABLE {tables}")
#pragma warning restore EF1002
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return found.Count == entities.Count && found.All(x => x.Checksum is not null)
            ? string.Join(' ', found.Select(x => x.Checksum))
            : null;
    }

    /// <summary>A row of MySQL's <c>CHECKSUM TABLE</c>, by its column names.</summary>
    private sealed record TableChecksum(string Table, long? Checksum);
}
