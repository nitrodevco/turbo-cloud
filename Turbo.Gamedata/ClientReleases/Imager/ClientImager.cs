using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Runtime.Jobs;
using Turbo.WebApi.Configuration;

namespace Turbo.Gamedata.ClientReleases.Imager;

/// <summary>
/// The imagers built with the client, in a folder among the releases, and the service that runs the
/// one the hotel wants (<c>scripts/imager/serve.mjs</c>). That is a process of its own, so images are
/// drawn while the hotel restarts. The two meet only in this folder: the hotel writes which build it
/// wants, and the service what became of it.
/// </summary>
internal sealed class ClientImager(
    ClientReleaseStore store,
    IOptions<WebApiConfig> web,
    TimeProvider time,
    ILogger<ClientImager> logger
)
{
    /// <summary>The folder among the releases the imagers are in.</summary>
    public const string FOLDER = "imager";

    private const string WANTED = "wanted.json";
    private const string STATE = "state.json";
    private const string UNFINISHED = ".new";

    /// <summary>What the service reads the imager's settings from, beside the hotel's own.</summary>
    private const string CLIENT_CONFIG = "nitro-config.json";

    /// <summary>The imager's compiled library, which a build that runs by itself has with it.</summary>
    private const string OWN_PACKAGES = "dist/node_modules";

    /// <summary>What a build is, besides the client's configuration.</summary>
    private static readonly string[] PARTS = ["dist", "data"];

    /// <summary>After this long without a word of it, the service does not run: it writes every 5 seconds.</summary>
    private static readonly TimeSpan SILENT = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan LOOK = TimeSpan.FromMilliseconds(250);

    private const string NOT_THERE =
        "The imager's service does not run on this server. docs/client-releases.md says how to start it.";

    private string Root => Path.Combine(store.Root, FOLDER);

    /// <summary>
    /// Keeps what a build left in the imager's package, to run while the repository is at another
    /// commit; null when it needs more than that, as those from before imagers were built here do.
    /// </summary>
    public ImagerBuild? Keep(string commit, string package, string clientConfig)
    {
        if (!Directory.Exists(Path.Combine(package, OWN_PACKAGES)) || !File.Exists(clientConfig))
            return null;

        // The same commit can be built again while the one before still runs.
        var build = new ImagerBuild($"{commit}-{time.GetUtcNow():yyyyMMddHHmmssfff}", commit);
        var folder = Directory.CreateDirectory(Path.Combine(Root, build.Build)).FullName;

        foreach (var part in PARTS)
            Copy(Path.Combine(package, part), Path.Combine(folder, part));

        File.Copy(Path.Combine(package, "package.json"), Path.Combine(folder, "package.json"));
        File.Copy(clientConfig, Path.Combine(folder, CLIENT_CONFIG));

        return build;
    }

    /// <summary>
    /// Asks the service to run the build, and waits for what becomes of it, which it gives in words. It
    /// does not throw: the client is live by now, and the imager before goes on when this one can't.
    /// Canceled, it only stops waiting.
    /// </summary>
    public async Task<string> HandOverAsync(
        ImagerBuild build,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        progress.Step("Starting the imager", 0);

        try
        {
            var request = await AskAsync(build).ConfigureAwait(false);

            while (true)
            {
                var state = await ReadAsync<ImagerServiceState>(STATE).ConfigureAwait(false);

                if (state?.Request == request)
                    return Outcome(state);

                if (!Runs(state))
                    return $"Its imager is ready. {NOT_THERE}";

                await Task.Delay(LOOK, time, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            return "Its imager is still starting.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The imager of {Commit} could not be handed over", build.Commit);

            return $"Its imager could not be handed over: {ex.Message}";
        }
    }

    /// <summary>Asks the service to start the build it was last given anew.</summary>
    /// <exception cref="InvalidOperationException">There is none, or no service.</exception>
    public async Task RestartAsync()
    {
        var wanted = await ReadAsync<WantedImager>(WANTED).ConfigureAwait(false)
            ?? throw new InvalidOperationException("No imager was built yet.");

        if (!Runs(await ReadAsync<ImagerServiceState>(STATE).ConfigureAwait(false)))
            throw new InvalidOperationException(NOT_THERE);

        await AskAsync(new ImagerBuild(wanted.Build, wanted.Commit)).ConfigureAwait(false);
    }

    public async Task<ClientImagerSnapshot> GetAsync()
    {
        var wanted = await ReadAsync<WantedImager>(WANTED).ConfigureAwait(false);
        var state = await ReadAsync<ImagerServiceState>(STATE).ConfigureAwait(false);
        var runs = Runs(state);
        var running = runs ? state?.Running : null;

        return new ClientImagerSnapshot
        {
            Status = (runs, wanted) switch
            {
                (false, _) => ClientImagerStatus.Absent,
                (_, null) => ClientImagerStatus.Waiting,
                _ when state?.Request != wanted.Request => ClientImagerStatus.Starting,
                _ when running is null => ClientImagerStatus.Down,
                _ => ClientImagerStatus.Running,
            },
            Wanted = wanted?.Commit,
            Running = running?.Commit,
            RunningSinceUtc = running?.Since,
            ListensAt = running?.Address,
            Problem = state?.Request == wanted?.Request ? state?.Failed : null,
            Log = state?.Log ?? [],
        };
    }

    /// <summary>Deletes every build but the one wanted, the one that runs and the one to go back to.</summary>
    public async Task TidyAsync()
    {
        if (!Directory.Exists(Root))
            return;

        var wanted = await ReadAsync<WantedImager>(WANTED).ConfigureAwait(false);
        var state = await ReadAsync<ImagerServiceState>(STATE).ConfigureAwait(false);
        string?[] needed = [wanted?.Build, state?.Running?.Build, state?.Last?.Build];

        foreach (var folder in Directory.EnumerateDirectories(Root))
        {
            if (needed.Contains(Path.GetFileName(folder)))
                continue;

            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "An imager no longer needed is still in {Path}", folder);
            }
        }
    }

    private async Task<string> AskAsync(ImagerBuild build)
    {
        var wanted = new WantedImager(
            Guid.NewGuid().ToString("N"),
            build.Build,
            build.Commit,
            HotelAddress()
        );
        var path = Path.Combine(Root, WANTED);

        // Moved there whole: the service looks every second.
        await File.WriteAllTextAsync(
                $"{path}{UNFINISHED}",
                JsonSerializer.Serialize(wanted, JsonSerializerOptions.Web),
                CancellationToken.None
            )
            .ConfigureAwait(false);
        File.Move($"{path}{UNFINISHED}", path, overwrite: true);

        return wanted.Request;
    }

    /// <summary>What the service wrote, or the hotel; null when it wrote none, or nothing that can be read.</summary>
    private async Task<T?> ReadAsync<T>(string file)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(
                await File.ReadAllTextAsync(Path.Combine(Root, file), CancellationToken.None)
                    .ConfigureAwait(false),
                JsonSerializerOptions.Web
            );
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(ex, "The imager's {File} can't be read", file);

            return null;
        }
    }

    private bool Runs(ImagerServiceState? state) =>
        state?.SeenAt is { } seen && time.GetUtcNow().UtcDateTime - seen.ToUniversalTime() < SILENT;

    private static string Outcome(ImagerServiceState state) =>
        (state.Failed, state.Running) switch
        {
            (null, _) => "Its imager draws the images now.",
            (var why, { } before) =>
                $"Its imager does not run, so the one of {before.Commit} goes on. {why}",
            (var why, null) => $"Its imager does not run. {why}",
        };

    /// <summary>The web host's address from this same server, which may listen on every address it has.</summary>
    private string HotelAddress()
    {
        var url = web.Value.Url.TrimEnd('/');

        foreach (var every in new[] { "://0.0.0.0", "://[::]", "://*", "://+" })
            url = url.Replace(every, "://127.0.0.1", StringComparison.Ordinal);

        return url;
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);

        foreach (
            var folder in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories)
        )
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, folder)));

        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)));
    }
}
