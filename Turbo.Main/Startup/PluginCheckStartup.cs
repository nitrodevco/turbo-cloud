using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;

namespace Turbo.Main.Startup;

/// <summary>
/// <c>Turbo.Main check-plugins</c>: whether this version of the server would take the plugins that are installed,
/// which an update asks of the new version while the old one still runs (<c>docs/deployment.md</c>).
/// </summary>
internal static class PluginCheckStartup
{
    /// <summary>A plugin that is turned on would not load on this version.</summary>
    public const int EXIT_REFUSED = 2;

    /// <summary>Returns the process exit code.</summary>
    public static async Task<int> RunCommandAsync(
        IConfiguration configuration,
        PluginCheckCommandOptions options,
        ILogger log,
        CancellationToken ct
    )
    {
        try
        {
            var problems = await PluginCheck
                .RunAsync(
                    configuration.GetSection(PluginConfig.SECTION_NAME).Get<PluginConfig>()
                        ?? new(),
                    log,
                    ct
                )
                .ConfigureAwait(false);

            if (options.OutPath is { } path)
                await PluginCheck.WriteAsync(problems, path, ct).ConfigureAwait(false);

            if (options.KnownPath is { } known)
                problems = await PluginCheck.NewAsync(problems, known, ct).ConfigureAwait(false);

            foreach (var problem in problems)
                log.LogError(
                    "Plugin {Key} {Version} would not load on this version: {Reason}",
                    problem.Key,
                    problem.Version,
                    problem.Reason
                );

            if (problems.Length > 0)
                return EXIT_REFUSED;

            log.LogInformation("This version takes every plugin that is turned on.");

            return DatabaseStartup.EXIT_OK;
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            log.LogCritical("The plugins could not be checked: {Reason}", ex.Message);

            return DatabaseStartup.EXIT_FAILED;
        }
    }

    public static void PrintUsage(ILogger log, string? error)
    {
        if (error is not null)
            log.LogError("{Error}", error);

        // Not through the logger: it puts a message on one line, and this is read, not parsed.
        System.Console.WriteLine(PluginCheckCommandLine.USAGE);
    }
}
