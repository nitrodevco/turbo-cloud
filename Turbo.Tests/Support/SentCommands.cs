using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Turbo.Tests.Support;

/// <summary>The queries a <see cref="SqliteDb"/> was sent, for what a read should not ask of the database at all.</summary>
public sealed class SentCommands : DbCommandInterceptor
{
    private readonly ConcurrentQueue<string> _sent = new();

    public void Clear() => _sent.Clear();

    /// <summary>The queries sent that read this table.</summary>
    public IReadOnlyList<string> Reading(string table) =>
        [
            .. _sent.Where(x =>
                Regex.IsMatch(x, $"(FROM|JOIN) \"{Regex.Escape(table)}\"", RegexOptions.None)
            ),
        ];

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default
    )
    {
        _sent.Enqueue(command.CommandText);

        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}
