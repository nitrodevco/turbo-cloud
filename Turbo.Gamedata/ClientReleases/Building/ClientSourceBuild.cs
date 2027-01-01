using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;
using Turbo.Runtime.Jobs;

namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>
/// Builds the client from its repository on this server, in one folder that is kept between builds
/// so its packages are installed once. What comes out is a release like one staff upload: no
/// hotel's packet ids are in it yet.
/// </summary>
internal sealed class ClientSourceBuild(
    BuildCommands commands,
    ClientGit git,
    ClientReleaseStore store,
    IOptionsMonitor<ClientUpdateConfig> config,
    TimeProvider time,
    ILogger<ClientSourceBuild> logger
)
{
    /// <summary>The folder among the releases the client's code is in.</summary>
    public const string FOLDER = "source";

    /// <summary>Comes with Node.js, and runs the Yarn the client's repository names.</summary>
    public const string COREPACK = "corepack";

    private const string CLIENT_PACKAGE = "@nitrodevco/nitro-react";
    private const string CLIENT_FOLDER = "packages/nitro-react";

    private string Folder => Path.Combine(store.Root, FOLDER);

    private string ClientFolder => Path.Combine(Folder, CLIENT_FOLDER);

    /// <summary>What this server lacks to build a client, in words; null when it can.</summary>
    public string? Problem =>
        new[] { (ClientGit.PROGRAM, "git"), ("node", "Node.js"), (COREPACK, "corepack") }
            .Where(x => !commands.Has(x.Item1))
            .Select(x => x.Item2)
            .ToList()
            is { Count: > 0 } missing
            ? $"This server can't build a client: it has no {string.Join(" and no ", missing)}. docs/client-releases.md says what to install."
            : null;

    /// <summary>Gets the newest commit of the branch.</summary>
    public async Task<GitCommit> FetchAsync(
        ClientRepositoryAccess from,
        string branch,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        progress.Step($"Fetching {branch}", 0);

        var commit = await WithinTimeAsync(
                token => git.CheckOutAsync(from, branch, Folder, token),
                ct
            )
            .ConfigureAwait(false);

        progress.Log($"{branch} is at {commit.Name}: {commit.Title}");

        return File.Exists(Path.Combine(ClientFolder, "package.json"))
            ? commit
            : throw new InvalidOperationException(
                $"That branch is not the client: it has no {CLIENT_FOLDER}."
            );
    }

    /// <summary>Builds the commit fetched; the caller keeps what arrives, or drops it.</summary>
    public async Task<ClientReleaseStore.Arrived> BuildAsync(
        GitCommit commit,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        var output = Path.Combine(ClientFolder, "dist");

        // So that a build which leaves nothing is not taken for the one before it.
        if (Directory.Exists(output))
            Directory.Delete(output, recursive: true);

        await WithinTimeAsync(
                async token =>
                {
                    progress.Step("Installing the client's packages", 0);
                    await YarnAsync(
                            ["workspaces", "focus", CLIENT_PACKAGE],
                            commit,
                            "The client's packages could not be installed",
                            progress,
                            token
                        )
                        .ConfigureAwait(false);

                    progress.Step("Building the client", 0);
                    await YarnAsync(
                            ["workspace", CLIENT_PACKAGE, "build"],
                            commit,
                            "The client did not build",
                            progress,
                            token
                        )
                        .ConfigureAwait(false);

                    return true;
                },
                ct
            )
            .ConfigureAwait(false);

        if (!Directory.Exists(output))
            throw new InvalidOperationException($"The build left nothing in {CLIENT_FOLDER}/dist.");

        return await store.PackAsync(output, ct).ConfigureAwait(false);
    }

    /// <summary>Deletes the client's code and everything installed for it.</summary>
    public void Clear()
    {
        if (!Directory.Exists(Folder))
            return;

        try
        {
            // Git writes its objects read-only, which Windows does not delete.
            if (OperatingSystem.IsWindows())
            {
                foreach (
                    var file in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories)
                )
                    File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(Folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "The client's code is still in {Path}", Folder);
        }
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
            // No hotel's ids: a deploy writes them in, so a release can go live with any.
            ["TURBO_MANIFEST_URL"] = "",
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
}
