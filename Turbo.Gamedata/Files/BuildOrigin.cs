using System;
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
    public static async Task<string?> OfAsync<T>(
        TurboDbContext dbCtx,
        object? stamp,
        object? besides,
        CancellationToken ct
    )
        where T : TurboEntity
    {
        if (await ChecksumAsync<T>(dbCtx, ct).ConfigureAwait(false) is not { } checksum)
            return null;

        return GamedataBytes.Hash(
            Encoding.UTF8.GetBytes(
                $"{CODE}\n{stamp}\n{checksum}\n{JsonSerializer.Serialize(besides)}"
            )
        );
    }

    /// <summary>
    /// What the table holds, as the database sums it up without sending a row. A stamp alone does
    /// not see a row changed by hand or by an import while the server was stopped, which a restart
    /// is expected to pick up.
    /// </summary>
    private static async Task<long?> ChecksumAsync<T>(TurboDbContext dbCtx, CancellationToken ct)
        where T : TurboEntity
    {
        var table = dbCtx.Model.FindEntityType(typeof(T))!.GetTableName()!;
        var found = await dbCtx
#pragma warning disable EF1002 // A table name cannot be a parameter; it is the model's own, quoted.
            .Database.SqlQueryRaw<TableChecksum>(
                $"CHECKSUM TABLE {DatabaseDump.Quote(table, sqlite: false)}"
            )
#pragma warning restore EF1002
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return found.Single().Checksum;
    }

    /// <summary>A row of MySQL's <c>CHECKSUM TABLE</c>, by its column names.</summary>
    private sealed record TableChecksum(string Table, long? Checksum);
}
