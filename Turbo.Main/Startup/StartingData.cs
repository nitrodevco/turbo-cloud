using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Turbo.Database.Context;

namespace Turbo.Main.Startup;

/// <summary>
/// What a new hotel starts with: the SQL files of <c>scripts/sql/fresh-start</c>, one for each
/// group of data, which are shipped beside the server. Each fills only tables with no rows, and
/// none needs another. See <c>docs/database.md</c>, "A new hotel's rows".
/// </summary>
internal static class StartingData
{
    private const string ALL = "all";
    private const string NONE = "none";
    private const string COMMENT = "--";
    private const string OPTIONAL = "Optional:";
    private const string SENTENCE_END = ". ";

    /// <summary>Where the files are, beside the server.</summary>
    public static string Folder { get; } =
        Path.Combine(AppContext.BaseDirectory, "sql", "fresh-start");

    /// <summary>Every file of a folder, by name; none when there is no such folder.</summary>
    public static IReadOnlyList<StartingDataFile> In(string folder) =>
        Directory.Exists(folder)
            ?
            [
                .. Directory
                    .EnumerateFiles(folder, "*.sql")
                    .Order(StringComparer.Ordinal)
                    .Select(Describe),
            ]
            : [];

    /// <summary>
    /// The files <paramref name="wanted"/> names, separated by spaces or commas: those named, or,
    /// each with a dash before it, all but those named. <c>all</c> and nothing at all are every
    /// file, <c>none</c> is no file. With an error when it names one there is not, or does both.
    /// </summary>
    public static (IReadOnlyList<StartingDataFile> Files, string? Error) Pick(
        IReadOnlyList<StartingDataFile> files,
        string? wanted
    )
    {
        var words = (wanted ?? string.Empty)
            .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.ToLowerInvariant())
            .ToList();

        switch (words)
        {
            case []:
            case [ALL]:
                return (files, null);
            case [NONE]:
                return ([], null);
        }

        var out_ = words.Where(x => x.StartsWith('-')).Select(x => x[1..]).ToHashSet();
        var in_ = words.Where(x => !x.StartsWith('-')).ToHashSet();
        var unknown = in_.Concat(out_).FirstOrDefault(x => !files.Any(f => f.Name == x));

        if (unknown is not null)
            return ([], $"There is no '{unknown}'. There are: {Names(files)}.");

        if (in_.Count > 0 && out_.Count > 0)
            return ([], "Name either the ones to have or, with a dash, the ones to leave out.");

        return (
            [.. files.Where(x => in_.Count > 0 ? in_.Contains(x.Name) : !out_.Contains(x.Name))],
            null
        );
    }

    /// <summary>
    /// Runs one file, all of it or, when it fails, none: rows go in before those they belong to,
    /// so a file left half done would fill the first half again. Returns the rows it added.
    /// </summary>
    public static async Task<int> RunAsync(
        TurboDbContext db,
        StartingDataFile file,
        CancellationToken ct
    )
    {
        var sql = await File.ReadAllTextAsync(file.Path, ct).ConfigureAwait(false);

        var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using var txScope = tx.ConfigureAwait(false);

        // Not ExecuteSqlRaw, which reads a brace in the text as a parameter.
        var command = db.Database.GetDbConnection().CreateCommand();
        await using var commandScope = command.ConfigureAwait(false);

        command.CommandText = sql;
        command.Transaction = tx.GetDbTransaction();

        var added = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

        await tx.CommitAsync(ct).ConfigureAwait(false);

        return added;
    }

    private static string Names(IEnumerable<StartingDataFile> files) =>
        string.Join(", ", files.Select(x => x.Name));

    /// <summary>
    /// The first sentence of the file's comments is what it holds. Whether it is optional is said in
    /// the same paragraph, as <c>Optional: without it...</c>.
    /// </summary>
    private static StartingDataFile Describe(string path)
    {
        var paragraph = string.Join(
            ' ',
            File.ReadLines(path)
                .Select(x => x.TrimEnd())
                .TakeWhile(x => x.StartsWith(COMMENT, StringComparison.Ordinal) && x != COMMENT)
                .Select(x => x[COMMENT.Length..].Trim())
        );
        var end = paragraph.IndexOf(SENTENCE_END, StringComparison.Ordinal);

        return new StartingDataFile(
            Path.GetFileNameWithoutExtension(path),
            end < 0 ? paragraph : paragraph[..(end + 1)],
            paragraph.Contains(OPTIONAL, StringComparison.Ordinal),
            path
        );
    }
}
