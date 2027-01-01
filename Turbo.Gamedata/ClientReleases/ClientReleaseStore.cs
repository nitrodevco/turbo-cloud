using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>The releases' zips, in one folder and named by their rows' ids.</summary>
internal sealed class ClientReleaseStore(
    IOptions<ClientUpdateConfig> config,
    IHostEnvironment environment,
    ILogger<ClientReleaseStore> logger
)
{
    private const string ARRIVING = ".part";
    private const int BYTES_PER_MEGABYTE = 1024 * 1024;

    // A zip never changes once it is kept, and its record is asked for whenever the panel looks.
    private readonly ConcurrentDictionary<int, ClientBuildRecord> _records = new();

    public string Root { get; } =
        Path.GetFullPath(config.Value.Directory, environment.ContentRootPath);

    public long UploadMaxBytes => (long)config.Value.UploadMaxMegabytes * BYTES_PER_MEGABYTE;

    /// <summary>
    /// Writes a zip that is arriving beside the others and checks it; the caller keeps it
    /// (<see cref="Keep"/>) or drops it (<see cref="Drop"/>).
    /// </summary>
    public Task<Arrived> TakeAsync(Stream zip, CancellationToken ct) =>
        TakeAsync(path => WriteAsync(zip, path, ct));

    /// <summary><see cref="TakeAsync(Stream, CancellationToken)"/> of what a build left in a folder.</summary>
    public Task<Arrived> PackAsync(string folder, CancellationToken ct) =>
        TakeAsync(path => ZipFile.CreateFromDirectoryAsync(folder, path, ct));

    private async Task<Arrived> TakeAsync(Func<string, Task> write)
    {
        Directory.CreateDirectory(Root);

        var path = Path.Combine(Root, $"{Guid.NewGuid():N}{ARRIVING}");
        var taken = false;

        try
        {
            await write(path).ConfigureAwait(false);

            using (var build = ClientBuildArchive.Open(path))
            {
                taken = true;

                return new Arrived(path, new FileInfo(path).Length, build.Record);
            }
        }
        finally
        {
            if (!taken)
                Drop(path);
        }
    }

    public void Keep(Arrived arrived, int releaseId)
    {
        File.Move(arrived.Path, PathOf(releaseId), overwrite: true);
        _records[releaseId] = arrived.Record;
    }

    public void Drop(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "A client release that was not kept is still in {Path}", path);
        }
    }

    public void Delete(int releaseId)
    {
        _records.TryRemove(releaseId, out _);
        Drop(PathOf(releaseId));
    }

    /// <summary>The release's build; throws <see cref="ArgumentException"/> when its zip is gone or unreadable.</summary>
    public ClientBuildArchive Open(int releaseId)
    {
        try
        {
            return ClientBuildArchive.Open(PathOf(releaseId));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ArgumentException("Its files are no longer on this server.", ex);
        }
    }

    /// <summary>What the release's build says of itself; throws as <see cref="Open"/> does.</summary>
    public ClientBuildRecord RecordOf(int releaseId)
    {
        if (_records.TryGetValue(releaseId, out var known) && File.Exists(PathOf(releaseId)))
            return known;

        using var build = Open(releaseId);

        return _records[releaseId] = build.Record;
    }

    /// <summary>Deletes what a server that stopped was still being sent.</summary>
    public void DropUnfinished()
    {
        if (!Directory.Exists(Root))
            return;

        foreach (var path in Directory.EnumerateFiles(Root, $"*{ARRIVING}"))
            Drop(path);
    }

    private string PathOf(int releaseId) =>
        Path.Combine(Root, FormattableString.Invariant($"{releaseId}.zip"));

    private async Task WriteAsync(Stream zip, string path, CancellationToken ct)
    {
        var file = File.Create(path);
        await using var fileScope = file.ConfigureAwait(false);

        var chunk = new byte[81920];
        int read;

        while ((read = await zip.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            if (file.Length + read > UploadMaxBytes)
                throw new ArgumentException(
                    $"The client is larger than {config.Value.UploadMaxMegabytes} MB (Turbo:ClientUpdate:UploadMaxMegabytes)."
                );

            await file.WriteAsync(chunk.AsMemory(0, read), ct).ConfigureAwait(false);
        }
    }

    /// <summary>A release that arrived and can be read, not kept yet.</summary>
    internal sealed record Arrived(string Path, long Size, ClientBuildRecord Record);
}
