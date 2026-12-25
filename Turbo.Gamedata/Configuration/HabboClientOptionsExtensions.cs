using System;
using Microsoft.Extensions.Options;
using Turbo.Habbo.Client;
using Turbo.Primitives.Gamedata;

namespace Turbo.Gamedata.Configuration;

/// <summary>Where the hotel keeps Habbo's HTML client, and the environment its settings follow.</summary>
internal static class HabboClientOptionsExtensions
{
    /// <summary>The bundle folder and the live settings, read again each time they are asked for.</summary>
    public static Func<HabboClientOptions> ClientOptions(
        this IAssetBundleStore store,
        IOptionsMonitor<GamedataConfig> config
    ) =>
        () =>
        {
            var settings = config.CurrentValue;

            return new HabboClientOptions
            {
                Root = store.Root,
                Environment = settings.ClientEnvironment,
                KeepReleases = settings.ClientKeepReleases,
            };
        };
}
