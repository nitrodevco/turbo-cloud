using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>
/// Runs the programs a client is fetched and built with (git, Node.js's corepack). Each gets the
/// environment given here and no more of the server's own: a client's build runs the packages it
/// uses, and the server's environment holds the database's password.
/// </summary>
/// <param name="folders">Where the programs are looked for, in order.</param>
/// <param name="environment">What each of them is run with.</param>
internal sealed partial class BuildCommands(
    IReadOnlyList<string> folders,
    IReadOnlyDictionary<string, string> environment
)
{
    private const string PATH = "PATH";

    /// <summary>
    /// The variables passed on when the server has them: where the user's files, caches and
    /// certificates are, the way to the internet, and what Windows starts nothing without.
    /// </summary>
    private static readonly string[] PASSED_ON =
    [
        "HOME",
        "USER",
        "LOGNAME",
        "LANG",
        "TZ",
        "TMPDIR",
        "TMP",
        "TEMP",
        "XDG_CACHE_HOME",
        "XDG_CONFIG_HOME",
        "XDG_DATA_HOME",
        "HTTP_PROXY",
        "HTTPS_PROXY",
        "ALL_PROXY",
        "NO_PROXY",
        "http_proxy",
        "https_proxy",
        "all_proxy",
        "no_proxy",
        "SSL_CERT_FILE",
        "SSL_CERT_DIR",
        "GIT_SSL_CAINFO",
        "NODE_EXTRA_CA_CERTS",
        "NODE_OPTIONS",
        "COREPACK_HOME",
        "COREPACK_NPM_REGISTRY",
        "SystemRoot",
        "SystemDrive",
        "windir",
        "ComSpec",
        "PATHEXT",
        "USERPROFILE",
        "APPDATA",
        "LOCALAPPDATA",
        "ProgramData",
        "ProgramFiles",
        "ProgramFiles(x86)",
        "NUMBER_OF_PROCESSORS",
        "PROCESSOR_ARCHITECTURE",
    ];

    /// <summary>
    /// The programs on this server's <c>PATH</c>, and in the folder <c>scripts/linux/install.sh</c>
    /// puts Node.js in, which a service's path does not have.
    /// </summary>
    public static BuildCommands OfThisServer()
    {
        var path = Environment.GetEnvironmentVariable(PATH) ?? "";
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var environment = new Dictionary<string, string>();

        foreach (var name in PASSED_ON)
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
                environment[name] = value;
        }

        return new BuildCommands(
            [
                .. path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries),
                Path.Combine(home, ".node", "bin"),
            ],
            environment
        );
    }

    /// <summary>Whether this server has the program.</summary>
    public bool Has(string program) => Find(program) is not null;

    /// <summary>
    /// Runs the program in <paramref name="folder"/> with <paramref name="more"/> added to its
    /// environment, gives each line it prints to <paramref name="print"/> and whether it is one of
    /// its errors, and returns its exit code. Canceled, it and everything it started are stopped
    /// first.
    /// </summary>
    public async Task<int> RunAsync(
        string program,
        IEnumerable<string> arguments,
        string folder,
        IReadOnlyDictionary<string, string> more,
        Action<string, bool> print,
        CancellationToken ct
    )
    {
        var file = Find(program)
            ?? throw new InvalidOperationException($"This server has no {program}.");
        var start = new ProcessStartInfo(file, arguments)
        {
            WorkingDirectory = folder,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        start.Environment.Clear();
        start.Environment[PATH] = string.Join(Path.PathSeparator, folders);

        foreach (var (name, value) in environment.Concat(more))
            start.Environment[name] = value;

        ct.ThrowIfCancellationRequested();

        using var process = Start(start, program);

        try
        {
            // Nothing is asked of anyone: a program that would wait for an answer gets none.
            process.StandardInput.Close();
            Yield(process);

            await foreach (var line in process.ReadAllLinesAsync(ct).ConfigureAwait(false))
                print(Codes().Replace(line.Content, "").TrimEnd(), line.StandardError);

            await process.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (Exception)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);

            throw;
        }

        return process.ExitCode;
    }

    private static Process Start(ProcessStartInfo start, string program)
    {
        try
        {
            return Process.Start(start)
                ?? throw new InvalidOperationException($"{program} did not start.");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException($"{program} did not start: {ex.Message}", ex);
        }
    }

    /// <summary>A build takes every core it finds; the hotel comes first.</summary>
    private static void Yield(Process process)
    {
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            // It ended already, or this system doesn't let it be changed: it runs all the same.
        }
    }

    private string? Find(string program)
    {
        string[] names = OperatingSystem.IsWindows()
            ? [$"{program}.exe", $"{program}.cmd"]
            : [program];

        return folders
            .SelectMany(folder => names.Select(name => Path.Combine(folder, name)))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>The codes a program colours its lines with.</summary>
    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]")]
    private static partial Regex Codes();
}
