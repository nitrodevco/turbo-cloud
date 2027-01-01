using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.ClientReleases.Imager;
using Turbo.Gamedata.Configuration;
using Turbo.Runtime.Jobs;

namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>
/// Builds the client from its repository on this server, and its imager where the hotel has one, in
/// one folder that is kept between builds so their packages are installed once. No packet ids are in
/// what comes out: the deploy that follows writes the hotel's ids and key into it
/// (<see cref="StampedClient"/>).
/// </summary>
internal sealed class ClientSourceBuild(
    BuildCommands commands,
    ClientGit git,
    ClientReleaseStore store,
    ClientImager imager,
    IOptionsMonitor<ClientUpdateConfig> config,
    TimeProvider time,
    ILogger<ClientSourceBuild> logger
) : IDisposable
{
    /// <summary>The folder among the releases the client's code is in.</summary>
    public const string FOLDER = "source";

    /// <summary>The folder among the releases the branch's commits are in, without their files.</summary>
    private const string HISTORY_FOLDER = "history";

    /// <summary>The fewest digits of a hash a commit is found by.</summary>
    private const int HASH_MIN_LENGTH = 7;

    /// <summary>Comes with Node.js, and runs the Yarn the client's repository names.</summary>
    public const string COREPACK = "corepack";

    private const string CLIENT_PACKAGE = "@nitrodevco/nitro-react";
    private const string CLIENT_FOLDER = "packages/nitro-react";
    private const string CLIENT_CONFIG = "public/config/nitro-config.json";
    private const string IMAGER_PACKAGE = "@nitrodevco/nitro-imager";
    private const string IMAGER_FOLDER = "packages/nitro-imager";

    // Two at once would write the same folder.
    private readonly SemaphoreSlim _history = new(1, 1);

    private string Folder => Path.Combine(store.Root, FOLDER);

    private string HistoryFolder => Path.Combine(store.Root, HISTORY_FOLDER);

    private string ClientFolder => Path.Combine(Folder, CLIENT_FOLDER);

    private string ImagerFolder => Path.Combine(Folder, IMAGER_FOLDER);

    private bool HasImager => File.Exists(Path.Combine(ImagerFolder, "package.json"));

    /// <summary>What this server lacks to build a client, in words; null when it can.</summary>
    public string? Problem =>
        new[] { (ClientGit.PROGRAM, "git"), ("node", "Node.js"), (COREPACK, "corepack") }
            .Where(x => !commands.Has(x.Item1))
            .Select(x => x.Item2)
            .ToList()
            is { Count: > 0 } missing
            ? $"This server can't build a client: it has no {string.Join(" and no ", missing)}. docs/client-releases.md says what to install."
            : null;

    /// <summary>The branch's commits, newest first.</summary>
    public async Task<IReadOnlyList<GitCommit>> ReadHistoryAsync(
        ClientRepositoryAccess from,
        string branch,
        CancellationToken ct
    )
    {
        await _history.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            return await git.ReadHistoryAsync(from, branch, HistoryFolder, ct)
                .ConfigureAwait(false);
        }
        finally
        {
            _history.Release();
        }
    }

    /// <summary>
    /// The commit of the branch that staff named by its hash, or the start of it. Only the
    /// branch's own are found: a host such as GitHub gives out the commits of anybody's fork under
    /// the repository's address, and a build runs what it is given.
    /// </summary>
    public async Task<ChosenCommit> FindAsync(
        ClientRepositoryAccess from,
        string branch,
        string hash,
        CancellationToken ct
    )
    {
        hash = hash.Trim();

        if (hash.Length < HASH_MIN_LENGTH || !hash.All(char.IsAsciiHexDigit))
            throw new ArgumentException(
                $"Give a commit by its hash, or the first {HASH_MIN_LENGTH} or more digits of it."
            );

        var commits = await ReadHistoryAsync(from, branch, ct).ConfigureAwait(false);
        var found = commits
            .Select((commit, behind) => new ChosenCommit(commit, behind))
            .Where(x => x.Commit.Hash.StartsWith(hash, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToList();

        return found.Count switch
        {
            1 => found[0],
            0 => throw new ArgumentException($"There is no commit {hash} on {branch}."),
            _ => throw new ArgumentException(
                $"More than one commit starts with {hash}. Give more of its hash."
            ),
        };
    }

    /// <summary>Gets the commit, or the newest one of the branch when it is null.</summary>
    public async Task<GitCommit> FetchAsync(
        ClientRepositoryAccess from,
        string branch,
        ChosenCommit? chosen,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        progress.Step($"Fetching {chosen?.Commit.Name ?? branch}", 0);

        var commit = await WithinTimeAsync(
                token => git.CheckOutAsync(from, branch, chosen, Folder, token),
                ct
            )
            .ConfigureAwait(false);

        progress.Log(
            chosen is null
                ? $"{branch} is at {commit.Name}: {commit.Title}"
                : $"{commit.Name} of {branch}: {commit.Title}"
        );

        return File.Exists(Path.Combine(ClientFolder, "package.json"))
            ? commit
            : throw new InvalidOperationException(
                $"{chosen?.Commit.Name ?? branch} is not the client: it has no {CLIENT_FOLDER}."
            );
    }

    /// <summary>
    /// Builds the commit fetched, and with <paramref name="withImager"/> its imager. The caller keeps
    /// the client that comes out, or drops it.
    /// </summary>
    public async Task<Built> BuildAsync(
        GitCommit commit,
        bool withImager,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        var output = Path.Combine(ClientFolder, "dist");

        Empty(output);

        var kept = await WithinTimeAsync(
                async token =>
                {
                    await InstallAsync(commit, withImager, progress, token).ConfigureAwait(false);
                    progress.Step("Building the client", 0);
                    await YarnAsync(
                            ["workspace", CLIENT_PACKAGE, "build"],
                            commit,
                            "The client did not build",
                            progress,
                            token
                        )
                        .ConfigureAwait(false);

                    return withImager
                        ? await MakeImagerAsync(commit, progress, token).ConfigureAwait(false)
                        : null;
                },
                ct
            )
            .ConfigureAwait(false);

        return Directory.Exists(output)
            ? new Built(await store.PackAsync(output, ct).ConfigureAwait(false), kept)
            : throw new InvalidOperationException(
                $"The build left nothing in {CLIENT_FOLDER}/dist."
            );
    }

    /// <summary>
    /// Builds the imager of the commit fetched alone, for a client that is live already; null when the
    /// commit has none the hotel can run, which the log says.
    /// </summary>
    public Task<ImagerBuild?> BuildImagerAsync(
        GitCommit commit,
        IHostJobProgress progress,
        CancellationToken ct
    ) =>
        WithinTimeAsync(
            async token =>
            {
                await InstallAsync(commit, withImager: true, progress, token).ConfigureAwait(false);

                return await MakeImagerAsync(commit, progress, token).ConfigureAwait(false);
            },
            ct
        );

    /// <summary>Deletes the client's code with everything installed for it, and the branch's commits.</summary>
    public async Task ClearAsync(CancellationToken ct)
    {
        await _history.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            Delete(Folder);
            Delete(HistoryFolder);
        }
        finally
        {
            _history.Release();
        }
    }

    public void Dispose() => _history.Dispose();

    /// <summary>So that a build which leaves nothing is not taken for the one before it.</summary>
    private static void Empty(string output)
    {
        if (Directory.Exists(output))
            Directory.Delete(output, recursive: true);
    }

    private void Delete(string folder)
    {
        if (!Directory.Exists(folder))
            return;

        try
        {
            // Git writes its objects read-only, which Windows does not delete.
            if (OperatingSystem.IsWindows())
            {
                foreach (
                    var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                )
                    File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "The client's code is still in {Path}", folder);
        }
    }

    /// <summary>
    /// Installs the client's packages, and the imager's with them where it is built too: what is not
    /// asked for is taken away again.
    /// </summary>
    private Task InstallAsync(
        GitCommit commit,
        bool withImager,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        progress.Step("Installing the client's packages", 0);

        return YarnAsync(
            [
                "workspaces",
                "focus",
                CLIENT_PACKAGE,
                .. withImager && HasImager ? [IMAGER_PACKAGE] : Array.Empty<string>(),
            ],
            commit,
            "The client's packages could not be installed",
            progress,
            ct
        );
    }

    /// <summary>Builds the imager, whose packages are installed, and keeps it where its service runs it from.</summary>
    private async Task<ImagerBuild?> MakeImagerAsync(
        GitCommit commit,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        ImagerBuild? kept = null;

        if (HasImager)
        {
            Empty(Path.Combine(ImagerFolder, "dist"));
            progress.Step("Building the imager", 0);
            await YarnAsync(
                    ["workspace", IMAGER_PACKAGE, "build"],
                    commit,
                    "The imager did not build",
                    progress,
                    ct
                )
                .ConfigureAwait(false);
            kept = imager.Keep(
                commit.Name,
                ImagerFolder,
                Path.Combine(ClientFolder, CLIENT_CONFIG)
            );
        }

        if (kept is null)
            progress.Log(
                $"{commit.Name} is from before the hotel could run the client's imager, so it has none to run."
            );

        return kept;
    }

    private async Task YarnAsync(
        string[] arguments,
        GitCommit commit,
        string failed,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        var environment = new Dictionary<string, string>
        {
            ["NITRO_BUILD"] = commit.Name,
            ["COREPACK_ENABLE_DOWNLOAD_PROMPT"] = "0",
            ["YARN_ENABLE_TELEMETRY"] = "0",
            ["YARN_ENABLE_PROGRESS_BARS"] = "0",
            ["NO_COLOR"] = "1",
        };
        var exit = await commands
            .RunAsync(
                COREPACK,
                ["yarn", .. arguments],
                Folder,
                environment,
                (line, _) =>
                {
                    if (line.Length > 0)
                        progress.Log(line);
                },
                ct
            )
            .ConfigureAwait(false);

        if (exit != 0)
            throw new InvalidOperationException($"{failed}; the log says why.");
    }

    private async Task<T> WithinTimeAsync<T>(
        Func<CancellationToken, Task<T>> work,
        CancellationToken ct
    )
    {
        var minutes = Math.Max(1, config.CurrentValue.BuildMinutes);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(minutes), time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

        try
        {
            return await work(either.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException(
                $"It took longer than {minutes} minutes and was stopped (Turbo:ClientUpdate:BuildMinutes).",
                ex
            );
        }
    }

    /// <summary>What a build left: the client, packed, and its imager when one was asked for and kept.</summary>
    internal sealed record Built(ClientReleaseStore.Packed Client, ImagerBuild? Imager);
}
