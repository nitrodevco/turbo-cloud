using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Plugins.Configuration;
using Turbo.Runtime.Secrets;

namespace Turbo.Plugins;

/// <summary>
/// Seals linked repositories' tokens (<see cref="SecretSealer"/>), so <c>plugins.json</c> alone
/// does not give them away. The key is <see cref="PluginConfig.SecretKey"/> when set, or else one
/// made once beside the plugins as <see cref="KEY_FILE"/>.
/// </summary>
internal sealed class PluginSecrets(IOptions<PluginConfig> config, ILogger<PluginSecrets> logger)
    : SecretSealer(
        UNREADABLE,
        "A linked repository's saved token",
        () =>
            new SecretKeySource(
                config.Value.SecretKey,
                "Turbo:Plugin:SecretKey",
                config.Value.PluginFolderPath,
                KEY_FILE
            ),
        logger
    )
{
    public const string KEY_FILE = ".plugin-key";

    public const string UNREADABLE = "The saved token can't be read with this key; enter it again.";
}
