using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.Gamedata;
using Turbo.Runtime.Secrets;

namespace Turbo.Gamedata.Assets.Publishing;

/// <summary>
/// Seals publish targets' passwords (<see cref="SecretSealer"/>), so a database dump alone does
/// not give them away. The key is <see cref="AssetBundleConfig.SecretKey"/> when set, or else one
/// made once and kept in the bundle folder as <see cref="KEY_FILE"/>.
/// </summary>
internal sealed class AssetPasswordSealer(
    IOptions<AssetBundleConfig> config,
    IAssetBundleStore store,
    ILogger<AssetPasswordSealer> logger
)
    : SecretSealer(
        UNREADABLE,
        "A publish target's saved password",
        () =>
            new SecretKeySource(
                config.Value.SecretKey,
                "Turbo:Assets:SecretKey",
                store.Root,
                KEY_FILE
            ),
        logger
    )
{
    public const string KEY_FILE = ".publish-key";

    public const string UNREADABLE =
        "The saved password can't be read with this key; enter it again.";
}
