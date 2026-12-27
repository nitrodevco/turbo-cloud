using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.Logging;
using Turbo.Contracts.Plugins;
using Turbo.Plugins.Configuration;

namespace Turbo.Plugins;

/// <summary>
/// The plugins on disk: the folders of <see cref="PluginConfig.DevPluginPaths"/>, then those of
/// <see cref="PluginConfig.PluginFolderPath"/>, one of a key only, and the folders whose manifest
/// could not be read.
/// </summary>
internal sealed record PluginDiscovery(
    List<(PluginManifest Manifest, string Folder)> Plugins,
    List<(string Folder, string Error)> Unreadable
)
{
    public static PluginDiscovery Find(PluginConfig config, ILogger logger)
    {
        var plugins = new List<(PluginManifest, string)>(capacity: 16);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unreadable = new List<(string, string)>();

        foreach (var devPath in config.DevPluginPaths)
        {
            var dir = Path.GetFullPath(devPath);

            if (!Directory.Exists(dir))
                continue;

            try
            {
                var manifest = PluginHelpers.ReadManifest(dir);

                if (seen.Add(manifest.Key))
                {
                    plugins.Add((manifest, dir));
                    logger.LogDebug("Discovered dev plugin {Key} from {Dir}", manifest.Key, dir);
                }
            }
            catch (Exception ex)
            {
                unreadable.Add((dir, ex.Message));
                logger.LogError(ex, "Failed to read dev plugin manifest in {Dir}", dir);
            }
        }

        if (!Directory.Exists(config.PluginFolderPath))
            return new PluginDiscovery(plugins, unreadable);

        foreach (var dir in Directory.EnumerateDirectories(config.PluginFolderPath))
        {
            // Dot-folders are the server's own (".versions": earlier versions kept to roll back to).
            if (Path.GetFileName(dir).StartsWith('.'))
                continue;

            try
            {
                // The hotel's own data plugin is stamped with this server's plugin API.
                var manifest = HotelDataPlugin.Own(dir, PluginHelpers.ReadManifest(dir));

                if (seen.Add(manifest.Key))
                    plugins.Add((manifest, dir));
            }
            catch (Exception ex)
            {
                unreadable.Add((dir, ex.Message));
                logger.LogError(ex, "Failed to read plugin manifest in {Dir}", dir);
            }
        }

        return new PluginDiscovery(plugins, unreadable);
    }
}
