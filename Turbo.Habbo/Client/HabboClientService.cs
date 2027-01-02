using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Assets.Asar;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Habbo.Client;

/// <summary>
/// <see cref="IHabboClientService"/>, as nitro-studio's <c>server/habbo-client.ts</c> takes the
/// client: each environment is asked which release it serves (<see cref="HabboClientSource"/>). A
/// release is downloaded once whichever environment served it, checked, and kept under the bundle
/// folder
/// (<c>.habbo-client/releases/&lt;version&gt;/</c>) with a <c>release.json</c>; the newest
/// <see cref="HabboClientOptions.KeepReleases"/>, and every one an environment is on, are kept.
/// </summary>
public sealed class HabboClientService(
    IHttpClientFactory httpClients,
    Func<HabboClientOptions> options,
    TimeProvider time,
    ILogger<HabboClientService> logger
) : IHabboClientService
{
    public const string FOLDER = ".habbo-client";
    private const string ENVIRONMENTS_FILE = "environments.json";
    private const string RELEASE_FILE = "release.json";

    private static readonly JsonSerializerOptions JSON = new() { WriteIndented = true };

    private readonly HabboClientSource _source = new(httpClients);
    private readonly ConcurrentDictionary<string, Task> _downloading = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _downloadErrors = new(
        StringComparer.Ordinal
    );

    /// <summary>
    /// Held for every read and write of <c>environments.json</c> and of a release's folder. Two
    /// downloads end side by side, and so do a download and a status read: Windows refuses to
    /// replace or rewrite a file another of them has open, which failed the download that asked.
    /// What looks whether a release is there, or in use, and acts on it does both in one hold: in
    /// two, a release was removed just as an environment went on it.
    /// </summary>
    private readonly SemaphoreSlim _state = new(1, 1);

    /// <summary>A release downloaded, checked and kept, by version: raised once its environments are on it.</summary>
    public event Action<string>? ReleaseDownloaded;

    private string Root => Path.Combine(options().Root, FOLDER);

    private string ReleasesRoot => Path.Combine(Root, "releases");

    public async Task<HabboClientStatus> GetStatusAsync(CancellationToken ct)
    {
        var environments = await ReadEnvironmentsAsync(ct).ConfigureAwait(false);
        var releases = await ReadReleasesAsync(ct).ConfigureAwait(false);
        var followed = Follow(environments);

        return new HabboClientStatus
        {
            Environments =
            [
                .. HabboClientSource.ENVIRONMENTS.Select(x =>
                {
                    var state = environments.GetValueOrDefault(x.Name) ?? new EnvironmentState();

                    return new HabboClientEnvironmentSnapshot
                    {
                        Environment = x.Name,
                        Host = x.Host,
                        CheckedAt = state.CheckedAt,
                        LiveVersion = state.LiveVersion,
                        Error = state.Error,
                        Version = state.Version,
                        Downloading =
                            state.LiveVersion is { } live && _downloading.ContainsKey(live),
                        DownloadError = state.LiveVersion is { } failed
                            ? _downloadErrors.GetValueOrDefault(failed)
                            : null,
                    };
                }),
            ],
            Releases = [.. releases.Select(x => x.Snapshot)],
            Follow = followed,
            Followed = followed is null ? null : environments[followed].Version,
        };
    }

    public async Task<HabboClientStatus> CheckAsync(bool wait, CancellationToken ct)
    {
        var started = new List<Task>();

        foreach (var (name, host) in HabboClientSource.ENVIRONMENTS)
        {
            var (version, url, error) = await _source.AskAsync(host, ct).ConfigureAwait(false);

            await UpdateEnvironmentAsync(
                    name,
                    state =>
                        error is null
                            ? state with
                            {
                                CheckedAt = time.GetUtcNow().UtcDateTime,
                                LiveVersion = version,
                                LiveUrl = url,
                                Error = null,
                            }
                            : state with
                            {
                                CheckedAt = time.GetUtcNow().UtcDateTime,
                                Error = error,
                            },
                    ct
                )
                .ConfigureAwait(false);

            if (error is not null || version is null || url is null)
                continue;

            if (!await AdoptAsync(name, version, ct).ConfigureAwait(false))
                started.Add(StartDownloadAsync(name, version, url));
        }

        if (wait)
        {
            foreach (var download in started)
            {
                try
                {
                    await download.WaitAsync(ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Said in the status; the next check tries again.
                }
            }
        }

        return await GetStatusAsync(ct).ConfigureAwait(false);
    }

    public async Task<bool> ForgetAsync(string version, CancellationToken ct)
    {
        if (!HabboClientSource.IsVersion(version))
            return false;

        await _state.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (_downloading.ContainsKey(version) || ReadRelease(version) is null)
                return false;

            var environments = await ReadEnvironmentsHeldAsync(ct).ConfigureAwait(false);

            Directory.Delete(Path.Combine(ReleasesRoot, version), recursive: true);

            foreach (
                var (name, state) in environments.Where(x => x.Value.Version == version).ToList()
            )
                environments[name] = state with { Version = null };

            // It is gone, whether the one who asked still waits or not.
            await WriteEnvironmentsHeldAsync(environments, CancellationToken.None)
                .ConfigureAwait(false);
        }
        finally
        {
            _state.Release();
        }

        logger.LogInformation("Habbo client release {Version} forgotten", version);

        return true;
    }

    public async Task<Stream?> OpenReleaseAsync(string version, CancellationToken ct)
    {
        if (!HabboClientSource.IsVersion(version) || _downloading.ContainsKey(version))
            return null;

        await _state.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (ReadRelease(version) is null)
                return null;

            // Shared for deleting too: a release forgotten or pruned while it is sent goes on being sent.
            return new FileStream(
                Path.Combine(ReleasesRoot, version, HabboClientSource.ASAR_FILE),
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read | FileShare.Delete,
                81920,
                useAsync: true
            );
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Replaced by a download that started between the look and the opening.
            return null;
        }
        finally
        {
            _state.Release();
        }
    }

    /// <summary>The release the hotel builds from - the followed environment's - opened; null when none is downloaded.</summary>
    public async Task<HabboClientRelease?> OpenFollowedAsync(CancellationToken ct)
    {
        await _state.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var environments = await ReadEnvironmentsHeldAsync(ct).ConfigureAwait(false);

            if (
                Follow(environments) is not { } followed
                || environments[followed].Version is not { } version
                || ReadRelease(version) is not { } release
            )
                return null;

            var asar = AsarArchive.Open(
                Path.Combine(ReleasesRoot, version, HabboClientSource.ASAR_FILE)
            );

            return new HabboClientRelease(
                version,
                followed,
                asar,
                HabboClientSource.RootOf(asar),
                release.Files.ToImmutableDictionary(
                    x => x.Path,
                    x => x.Sha256,
                    StringComparer.Ordinal
                )
            );
        }
        finally
        {
            _state.Release();
        }
    }

    /// <summary>
    /// The environment the hotel builds from: <see cref="HabboClientOptions.Environment"/>, or with
    /// <c>auto</c> the first (production, then sandbox) that has a release downloaded.
    /// </summary>
    private string? Follow(IReadOnlyDictionary<string, EnvironmentState> environments)
    {
        var wanted = options().Environment.Trim().ToLowerInvariant();

        if (HabboClientSource.ENVIRONMENTS.Any(x => x.Name == wanted))
            return environments.GetValueOrDefault(wanted)?.Version is null ? null : wanted;

        return HabboClientSource
            .ENVIRONMENTS.Select(x => x.Name)
            .FirstOrDefault(x => environments.GetValueOrDefault(x)?.Version is not null);
    }

    /// <summary>
    /// The download of a release, started unless it runs already. It is listed before it starts,
    /// and takes itself off the list as it ends: one that ended before it was listed would stay on
    /// it, and the release could not be opened, forgotten or asked for again until a restart.
    /// </summary>
    private Task StartDownloadAsync(string environment, string version, string url)
    {
        var start = new Task<Task>(() => DownloadAndAdoptAsync(environment, version, url));
        var download = start.Unwrap();
        var listed = _downloading.GetOrAdd(version, download);

        if (ReferenceEquals(listed, download))
            start.Start(TaskScheduler.Default);

        return listed;
    }

    private async Task DownloadAndAdoptAsync(string environment, string version, string url)
    {
        try
        {
            await DownloadAsync(version, url, CancellationToken.None).ConfigureAwait(false);
            _downloadErrors.TryRemove(version, out _);
            await AdoptAsync(environment, version, CancellationToken.None).ConfigureAwait(false);

            // Any other environment on the same release has it too.
            foreach (var (name, _) in HabboClientSource.ENVIRONMENTS)
            {
                var state = (
                    await ReadEnvironmentsAsync(CancellationToken.None).ConfigureAwait(false)
                ).GetValueOrDefault(name);

                if (name != environment && state?.LiveVersion == version)
                    await AdoptAsync(name, version, CancellationToken.None).ConfigureAwait(false);
            }

            await PruneAsync(CancellationToken.None).ConfigureAwait(false);
            ReleaseDownloaded?.Invoke(version);
        }
        catch (Exception ex)
        {
            _downloadErrors[version] = ex.Message;
            logger.LogWarning(
                ex,
                "Habbo client release {Version} could not be downloaded from {Url}",
                version,
                url
            );

            throw;
        }
        finally
        {
            _downloading.TryRemove(version, out _);
        }
    }

    /// <summary>Downloads and checks a release into a folder of its own, beside its place until it is whole.</summary>
    private async Task DownloadAsync(string version, string url, CancellationToken ct)
    {
        var final = Path.Combine(ReleasesRoot, version);
        var partial = final + ".partial";

        if (Directory.Exists(partial))
            Directory.Delete(partial, recursive: true);

        Directory.CreateDirectory(partial);

        try
        {
            logger.LogInformation(
                "Downloading Habbo client release {Version} from {Url}",
                version,
                url
            );

            var download = await _source
                .DownloadAsync(url, partial, null, ct)
                .ConfigureAwait(false);
            var release = new ReleaseFile
            {
                Version = version,
                ReleaseId = download.ReleaseId ?? version,
                Url = download.Source,
                DownloadedAt = time.GetUtcNow().UtcDateTime,
                BuiltAt = download.BuiltAt,
                Environments = [],
                Files = [.. download.Files],
                Size = download.Size,
            };

            await File.WriteAllTextAsync(
                    Path.Combine(partial, RELEASE_FILE),
                    JsonSerializer.Serialize(release, JSON),
                    ct
                )
                .ConfigureAwait(false);

            if (Directory.Exists(final))
                Directory.Delete(final, recursive: true);

            Directory.Move(partial, final);
            logger.LogInformation(
                "Habbo client release {Version} downloaded: {Files} files checked",
                version,
                download.Files.Count
            );
        }
        catch
        {
            if (Directory.Exists(partial))
                Directory.Delete(partial, recursive: true);

            throw;
        }
    }

    /// <summary>Puts an environment on a release that is kept; false when it is not there.</summary>
    private async Task<bool> AdoptAsync(string environment, string version, CancellationToken ct)
    {
        await _state.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (ReadRelease(version) is not { } release)
                return false;

            if (!release.Environments.Contains(environment))
            {
                release = release with { Environments = [.. release.Environments, environment] };
                await File.WriteAllTextAsync(
                        Path.Combine(ReleasesRoot, version, RELEASE_FILE),
                        JsonSerializer.Serialize(release, JSON),
                        ct
                    )
                    .ConfigureAwait(false);
            }

            await UpdateEnvironmentHeldAsync(environment, x => x with { Version = version }, ct)
                .ConfigureAwait(false);

            return true;
        }
        finally
        {
            _state.Release();
        }
    }

    /// <summary>Removes releases past the newest kept, but none an environment is on.</summary>
    private async Task PruneAsync(CancellationToken ct)
    {
        await _state.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var environments = await ReadEnvironmentsHeldAsync(ct).ConfigureAwait(false);
            var used = environments
                .Values.Select(x => x.Version)
                .OfType<string>()
                .ToHashSet(StringComparer.Ordinal);

            foreach (var release in ReadReleases().Skip(Math.Max(1, options().KeepReleases)))
            {
                if (
                    used.Contains(release.File.Version)
                    || _downloading.ContainsKey(release.File.Version)
                )
                    continue;

                Directory.Delete(Path.Combine(ReleasesRoot, release.File.Version), recursive: true);
                logger.LogInformation(
                    "Habbo client release {Version} removed: older than the ones kept",
                    release.File.Version
                );
            }
        }
        finally
        {
            _state.Release();
        }
    }

    private async Task<
        List<(ReleaseFile File, HabboClientReleaseSnapshot Snapshot)>
    > ReadReleasesAsync(CancellationToken ct)
    {
        await _state.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            return ReadReleases();
        }
        finally
        {
            _state.Release();
        }
    }

    /// <summary>A release kept, read from its folder. The caller holds <see cref="_state"/>.</summary>
    private ReleaseFile? ReadRelease(string version)
    {
        var path = Path.Combine(ReleasesRoot, version, RELEASE_FILE);

        if (
            !HabboClientSource.IsVersion(version)
            || !File.Exists(path)
            || !File.Exists(Path.Combine(ReleasesRoot, version, HabboClientSource.ASAR_FILE))
        )
            return null;

        try
        {
            return JsonSerializer.Deserialize<ReleaseFile>(File.ReadAllText(path), JSON);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Every release downloaded, newest first. The caller holds <see cref="_state"/>.</summary>
    private List<(ReleaseFile File, HabboClientReleaseSnapshot Snapshot)> ReadReleases()
    {
        if (!Directory.Exists(ReleasesRoot))
            return [];

        return
        [
            .. Directory
                .EnumerateDirectories(ReleasesRoot)
                .Select(Path.GetFileName)
                .Where(x => x is not null && !x.EndsWith(".partial", StringComparison.Ordinal))
                .Select(x => ReadRelease(x!))
                .OfType<ReleaseFile>()
                .OrderByDescending(x => x.DownloadedAt)
                .Select(x =>
                    (
                        x,
                        new HabboClientReleaseSnapshot
                        {
                            Version = x.Version,
                            ReleaseId = x.ReleaseId,
                            Url = x.Url,
                            DownloadedAt = x.DownloadedAt,
                            BuiltAt = x.BuiltAt,
                            Environments = [.. x.Environments],
                            FileCount = x.Files.Count,
                            Libraries =
                            [
                                .. x
                                    .Files.Select(f => f.Path)
                                    .Where(p => p.EndsWith(".hab", StringComparison.Ordinal))
                                    .Order(StringComparer.Ordinal),
                            ],
                            Size = x.Size,
                        }
                    )
                ),
        ];
    }

    private async Task<Dictionary<string, EnvironmentState>> ReadEnvironmentsAsync(
        CancellationToken ct
    )
    {
        await _state.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            return await ReadEnvironmentsHeldAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _state.Release();
        }
    }

    /// <summary>What each environment is on, from its file. The caller holds <see cref="_state"/>.</summary>
    private async Task<Dictionary<string, EnvironmentState>> ReadEnvironmentsHeldAsync(
        CancellationToken ct
    )
    {
        var path = Path.Combine(Root, ENVIRONMENTS_FILE);

        if (!File.Exists(path))
            return [with(StringComparer.Ordinal)];

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, EnvironmentState>>(
                await File.ReadAllTextAsync(path, ct).ConfigureAwait(false),
                JSON
            ) ?? [with(StringComparer.Ordinal)];
        }
        catch (JsonException)
        {
            return [with(StringComparer.Ordinal)];
        }
    }

    private async Task UpdateEnvironmentAsync(
        string name,
        Func<EnvironmentState, EnvironmentState> change,
        CancellationToken ct
    )
    {
        await _state.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            await UpdateEnvironmentHeldAsync(name, change, ct).ConfigureAwait(false);
        }
        finally
        {
            _state.Release();
        }
    }

    /// <summary>The same, for a caller that holds <see cref="_state"/>.</summary>
    private async Task UpdateEnvironmentHeldAsync(
        string name,
        Func<EnvironmentState, EnvironmentState> change,
        CancellationToken ct
    )
    {
        var environments = await ReadEnvironmentsHeldAsync(ct).ConfigureAwait(false);

        environments[name] = change(environments.GetValueOrDefault(name) ?? new EnvironmentState());
        await WriteEnvironmentsHeldAsync(environments, ct).ConfigureAwait(false);
    }

    /// <summary>Replaces the environments' file. The caller holds <see cref="_state"/>.</summary>
    private async Task WriteEnvironmentsHeldAsync(
        Dictionary<string, EnvironmentState> environments,
        CancellationToken ct
    )
    {
        Directory.CreateDirectory(Root);

        var path = Path.Combine(Root, ENVIRONMENTS_FILE);
        var temp = $"{path}.{Guid.NewGuid():N}.part";

        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(environments, JSON), ct)
            .ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }

    private sealed record EnvironmentState
    {
        public DateTime? CheckedAt { get; init; }
        public string? LiveVersion { get; init; }
        public string? LiveUrl { get; init; }
        public string? Error { get; init; }
        public string? Version { get; init; }
    }

    private sealed record ReleaseFile
    {
        public required string Version { get; init; }
        public required string ReleaseId { get; init; }
        public required string Url { get; init; }
        public required DateTime DownloadedAt { get; init; }
        public DateTime? BuiltAt { get; init; }
        public required List<string> Environments { get; init; }
        public required List<HabboClientReleaseFile> Files { get; init; }
        public required long Size { get; init; }
    }
}
