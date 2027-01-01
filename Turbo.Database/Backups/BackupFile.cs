using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Turbo.Database.Backups;

/// <summary>
/// A file tables are written out to as SQL: readable by the server's user only, as it holds the whole of them,
/// and there once it is whole or not at all. A failure never leaves a cut-off backup under its name. One whose
/// name ends in <see cref="COMPRESSED_EXTENSION"/> is compressed.
/// </summary>
public static class BackupFile
{
    public const string COMPRESSED_EXTENSION = ".gz";

    /// <summary>What a file still being written is called, after its own name.</summary>
    public const string PARTIAL_EXTENSION = ".partial";

    /// <summary>
    /// Writes <paramref name="path"/> with <paramref name="write"/>. The name must be free: a backup is never
    /// written over.
    /// </summary>
    public static async Task<T> WriteAsync<T>(
        string path,
        ILogger logger,
        Func<TextWriter, Task<T>> write
    )
    {
        var partial = path + PARTIAL_EXTENSION;

        try
        {
            T result;

            // The writer closes the file before it is moved into place.
            var writer = new StreamWriter(Written(partial, path), new UTF8Encoding(false));
            await using (writer.ConfigureAwait(false))
                result = await write(writer).ConfigureAwait(false);

            File.Move(partial, path);

            return result;
        }
        catch
        {
            try
            {
                File.Delete(partial);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not delete {File}, a backup that failed", partial);
            }

            throw;
        }
    }

    /// <summary>The SQL in <paramref name="path"/>, to read from its start.</summary>
    public static StreamReader Open(string path)
    {
        Stream file = new FileStream(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.Read,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            }
        );

        return new StreamReader(
            IsCompressed(path) ? new GZipStream(file, CompressionMode.Decompress) : file,
            Encoding.UTF8
        );
    }

    private static Stream Written(string partial, string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous,
        };

        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        var file = new FileStream(partial, options);

        // The hotel may be closed while it waits for this, and the fastest level is small enough.
        return IsCompressed(path) ? new GZipStream(file, CompressionLevel.Fastest) : file;
    }

    private static bool IsCompressed(string path) =>
        path.EndsWith(COMPRESSED_EXTENSION, StringComparison.OrdinalIgnoreCase);
}
