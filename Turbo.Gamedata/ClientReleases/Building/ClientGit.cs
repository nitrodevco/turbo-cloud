using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>
/// Reads the client's repository with the <c>git</c> of this server, so any host will do. What git
/// says went wrong is thrown as an <see cref="InvalidOperationException"/> in words for the panel.
/// </summary>
internal sealed class ClientGit(BuildCommands commands, TimeProvider time)
{
    public const string PROGRAM = "git";

    private const string HEADS = "refs/heads/";

    /// <summary>How long a host may take to say which branches it has.</summary>
    private static readonly TimeSpan ASK_TIMEOUT = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Nobody is there to enter a password, git's own messages are looked for in English, and a
    /// repository may only be read over the web, wherever its address leads.
    /// </summary>
    private static readonly Dictionary<string, string> ENVIRONMENT = new()
    {
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["GCM_INTERACTIVE"] = "never",
        ["GIT_ALLOW_PROTOCOL"] = "https:http",
        ["LC_ALL"] = "C",
    };

    /// <summary>
    /// Settings every command is given: no password of the server's own user is sent, and no
    /// clean-up goes on in the background after a command has ended.
    /// </summary>
    private static readonly string[] SETTINGS =
    [
        "-c",
        "credential.helper=",
        "-c",
        "gc.autoDetach=false",
        "-c",
        "maintenance.autoDetach=false",
        "-c",
        "core.longpaths=true",
    ];

    /// <summary>The repository's branches and where each is.</summary>
    public async Task<GitBranches> ReadAsync(ClientRepositoryAccess from, CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(ASK_TIMEOUT, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

        List<string> lines;

        try
        {
            lines = await RunAsync(
                    from,
                    Path.GetTempPath(),
                    ["ls-remote", "--symref", "--", from.Url, "HEAD", $"{HEADS}*"],
                    either.Token
                )
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException(
                $"The repository's host did not answer within {ASK_TIMEOUT.TotalSeconds:0} seconds.",
                ex
            );
        }

        const string SYMBOLIC = "ref: ";
        var commits = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string? start = null;

        // "ref: refs/heads/main<tab>HEAD", then "<commit><tab><ref>" each.
        foreach (var parts in lines.Select(x => x.Split('\t')).Where(x => x.Length == 2))
        {
            if (
                parts[1] == "HEAD"
                && parts[0].StartsWith(SYMBOLIC + HEADS, StringComparison.Ordinal)
            )
                start = parts[0][(SYMBOLIC + HEADS).Length..];
            else if (parts[1].StartsWith(HEADS, StringComparison.Ordinal))
                commits[parts[1][HEADS.Length..]] = parts[0];
        }

        return new GitBranches(
            commits,
            start is not null && commits.ContainsKey(start) ? start : null
        );
    }

    /// <summary>
    /// Makes <paramref name="folder"/> the newest commit of the branch, without its history. What
    /// git ignores there stays, the packages a build installed among it.
    /// </summary>
    public async Task<GitCommit> CheckOutAsync(
        ClientRepositoryAccess from,
        string branch,
        string folder,
        CancellationToken ct
    )
    {
        Directory.CreateDirectory(folder);
        DropLocks(Path.Combine(folder, ".git"));

        await RunAsync(from, folder, ["init", "--quiet"], ct).ConfigureAwait(false);
        await RunAsync(
                from,
                folder,
                [
                    "fetch",
                    "--quiet",
                    "--force",
                    "--depth=1",
                    "--no-tags",
                    "--",
                    from.Url,
                    $"{HEADS}{branch}",
                ],
                ct
            )
            .ConfigureAwait(false);
        await RunAsync(
                from,
                folder,
                ["checkout", "--quiet", "--force", "--detach", "FETCH_HEAD"],
                ct
            )
            .ConfigureAwait(false);
        await RunAsync(from, folder, ["clean", "--quiet", "-ffd"], ct).ConfigureAwait(false);

        var commit = await RunAsync(from, folder, ["log", "-1", "--format=%H%n%s"], ct)
            .ConfigureAwait(false);

        return new GitCommit(commit[0], commit.ElementAtOrDefault(1) ?? "");
    }

    /// <summary>Runs git and gives its answer, without its warnings; throws in words when it failed.</summary>
    private async Task<List<string>> RunAsync(
        ClientRepositoryAccess from,
        string folder,
        string[] arguments,
        CancellationToken ct
    )
    {
        var answer = new List<string>();
        var errors = new List<string>();
        var exit = await commands
            .RunAsync(
                PROGRAM,
                [.. SETTINGS, .. arguments],
                folder,
                ENVIRONMENT.Concat(from.Environment).ToDictionary(),
                (line, isError) => (isError ? errors : answer).Add(line),
                ct
            )
            .ConfigureAwait(false);

        return exit == 0 ? answer : throw new InvalidOperationException(ProblemOf(from, errors));
    }

    private static string ProblemOf(ClientRepositoryAccess from, List<string> errors)
    {
        string[] refusals =
        [
            "could not read Username",
            "could not read Password",
            "Authentication failed",
            "returned error: 401",
            "returned error: 403",
            "returned error: 404",
            "not found",
        ];

        if (errors.Any(x => refusals.Any(y => x.Contains(y, StringComparison.OrdinalIgnoreCase))))
            return from.HasToken
                ? "The access token does not open the repository, or there is none at that address."
                : "The repository is private, or there is none at that address. A private one needs an access token that may read it.";

        var said = errors.LastOrDefault(x => x.StartsWith("fatal: ", StringComparison.Ordinal))
            ?? errors.LastOrDefault(x => x.Length > 0);

        return said is null
            ? "git failed and did not say why."
            : $"git could not do it: {said.Replace("fatal: ", "", StringComparison.Ordinal)}";
    }

    /// <summary>Git leaves these behind when it is stopped, and then refuses to run.</summary>
    private static void DropLocks(string folder)
    {
        if (!Directory.Exists(folder))
            return;

        foreach (
            var path in Directory.EnumerateFiles(folder, "*.lock", SearchOption.AllDirectories)
        )
            File.Delete(path);
    }
}
