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
    private const string UNFINISHED = ".part";

    // A zip never changes once it is kept, and its record is asked for whenever the panel looks.
    private readonly ConcurrentDictionary<int, ClientBuildRecord> _records = new();

    public string Root { get; } =
        Path.GetFullPath(config.Value.Directory, environment.ContentRootPath);

    /// <summary>
    /// Makes a zip of what a build left in a folder, beside the others, and checks it; the caller
    /// keeps it (<see cref="Keep"/>) or drops it (<see cref="Drop"/>).
    /// </summary>
    public async Task<Packed> PackAsync(string folder, CancellationToken ct)
    {
        Directory.CreateDirectory(Root);

        var path = Path.Combine(Root, $"{Guid.NewGuid():N}{UNFINISHED}");
        var kept = false;

        try
        {
            await ZipFile.CreateFromDirectoryAsync(folder, path, ct).ConfigureAwait(false);

            using var build = ClientBuildArchive.Open(path);

            kept = true;

            return new Packed(path, new FileInfo(path).Length, build.Record);
        }
        finally
        {
            if (!kept)
                Drop(path);
        }
    }

    public void Keep(Packed packed, int releaseId)
    {
        File.Move(packed.Path, PathOf(releaseId), overwrite: true);
        _records[releaseId] = packed.Record;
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

    /// <summary>Deletes what a server that stopped was still packing.</summary>
    public void DropUnfinished()
    {
        if (!Directory.Exists(Root))
            return;

        foreach (var path in Directory.EnumerateFiles(Root, $"*{UNFINISHED}"))
            Drop(path);
    }

    private string PathOf(int releaseId) =>
        Path.Combine(Root, FormattableString.Invariant($"{releaseId}.zip"));

    /// <summary>A build that is packed and can be read, not kept yet.</summary>
    internal sealed record Packed(string Path, long Size, ClientBuildRecord Record);
}
