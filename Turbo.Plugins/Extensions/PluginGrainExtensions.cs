using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Turbo.Contracts.Plugins;
using Turbo.Plugins.Compilation;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Grains;

namespace Turbo.Plugins.Extensions;

public static class PluginGrainExtensions
{
    /// <summary>
    /// Compiles and loads the plugins whose manifest says <see cref="PluginManifest.RequiresRestart"/>,
    /// and gives the silo their grains: called before Orleans is added, as its grain types are fixed
    /// once it is built. The plugins themselves start with the others, over this code. One that is
    /// turned off, refused or does not compile is left out, and the plugin manager says why when
    /// it loads the plugins; nothing here keeps the hotel from opening.
    /// </summary>
    public static async Task AddTurboPluginGrainsAsync(
        this HostApplicationBuilder builder,
        ILogger logger,
        CancellationToken ct
    )
    {
        var config = builder.Configuration.GetSection(PluginConfig.SECTION_NAME).Get<PluginConfig>()
            ?? new PluginConfig();
        var plugins = new PluginGrainHost();
        var candidates = new List<PluginGrains>();
        var compiler = new PluginCompiler(config.PluginFolderPath, logger);
        var disabled = new PluginStateFile(config.PluginFolderPath).ReadDisabled(logger);

        foreach (var (manifest, folder) in PluginDiscovery.Find(config, logger).Plugins)
        {
            if (
                !manifest.RequiresRestart
                || disabled.Contains(manifest.Key)
                || PluginApi.Refusal(manifest) is not null
            )
                continue;

            try
            {
                candidates.Add(
                    new PluginGrains(
                        manifest.Key,
                        await compiler
                            .LoadAsync(manifest, folder, run: null, ct)
                            .ConfigureAwait(false)
                    )
                );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(
                    "The hotel starts without the grains of plugin {Key}: {Reason}",
                    manifest.Key,
                    ex.Message
                );
            }
        }

        builder.Services.AddPluginGrains(plugins, candidates, logger);
    }
}
