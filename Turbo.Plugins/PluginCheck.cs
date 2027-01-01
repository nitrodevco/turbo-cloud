using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Contracts.Plugins;
using Turbo.Plugins.Compilation;
using Turbo.Plugins.Configuration;

namespace Turbo.Plugins;

/// <summary>
/// Whether this version of the server would take the plugins that are installed and turned on, asked of a new
/// version before it takes the place of the one running. Each is held to what loading it holds it to, its
/// plugin API, its folder and its compile, and none is loaded. The compiles go into the cache, so the new
/// version starts without making them again.
/// </summary>
public static class PluginCheck
{
    private const char SEPARATOR = '\t';

    /// <summary>The plugins this version would not take, by key.</summary>
    public static async Task<ImmutableArray<PluginProblem>> RunAsync(
        PluginConfig config,
        ILogger logger,
        CancellationToken ct
    )
    {
        var found = PluginDiscovery.Find(config, logger);
        var disabled = new PluginStateFile(config.PluginFolderPath).ReadDisabled(logger);
        var compiler = new PluginCompiler(config.PluginFolderPath, logger);
        var problems = new List<PluginProblem>();

        // Its key and version are in the manifest that can't be read, so it goes by its folder.
        foreach (var (folder, error) in found.Unreadable)
            problems.Add(new PluginProblem(Path.GetFileName(folder), "?", OneLine(error)));

        foreach (var (manifest, folder) in found.Plugins)
            if (
                !disabled.Contains(manifest.Key)
                && await ReasonAsync(compiler, manifest, folder, logger, ct).ConfigureAwait(false)
                    is { } reason
            )
                problems.Add(new PluginProblem(manifest.Key, manifest.Version, OneLine(reason)));

        return [.. problems.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The problems not in the file an earlier check wrote (<see cref="WriteAsync"/>).</summary>
    public static async Task<ImmutableArray<PluginProblem>> NewAsync(
        ImmutableArray<PluginProblem> problems,
        string knownPath,
        CancellationToken ct
    )
    {
        if (!File.Exists(knownPath))
            return problems;

        var known = (await File.ReadAllLinesAsync(knownPath, ct).ConfigureAwait(false))
            .Select(line => line.Split(SEPARATOR)[0])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return [.. problems.Where(x => !known.Contains(x.Id))];
    }

    /// <summary>Writes a line for each: its key and version, a tab, and why it is not taken.</summary>
    public static Task WriteAsync(
        ImmutableArray<PluginProblem> problems,
        string path,
        CancellationToken ct
    ) => File.WriteAllLinesAsync(path, problems.Select(x => $"{x.Id}{SEPARATOR}{x.Reason}"), ct);

    private static async Task<string?> ReasonAsync(
        PluginCompiler compiler,
        PluginManifest manifest,
        string folder,
        ILogger logger,
        CancellationToken ct
    )
    {
        if (PluginApi.Refusal(manifest) is { } refusal)
            return refusal;

        try
        {
            await compiler.CheckAsync(manifest, folder, ct).ConfigureAwait(false);

            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Whatever it is, loading the plugin would end in it too. The one who asked says it.
            logger.LogDebug(ex, "Plugin {Key} would not load", manifest.Key);

            return ex.Message;
        }
    }

    private static string OneLine(string text) =>
        text.ReplaceLineEndings(" ").Replace(SEPARATOR, ' ');
}
