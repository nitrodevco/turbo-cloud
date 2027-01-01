using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;
using Turbo.Runtime.Secrets;

namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>
/// Seals the access token of the client's repository (<see cref="SecretSealer"/>), so a database
/// dump alone does not give it away. The key is <see cref="ClientUpdateConfig.SecretKey"/> when
/// set, or else one made once and kept in the release folder as <see cref="KEY_FILE"/>.
/// </summary>
internal sealed class ClientRepositorySealer(
    IOptions<ClientUpdateConfig> config,
    ClientReleaseStore store,
    ILogger<ClientRepositorySealer> logger
)
    : SecretSealer(
        UNREADABLE,
        "The client repository's saved token",
        () =>
            new SecretKeySource(
                config.Value.SecretKey,
                "Turbo:ClientUpdate:SecretKey",
                store.Root,
                KEY_FILE
            ),
        logger
    )
{
    public const string KEY_FILE = ".repository-key";

    public const string UNREADABLE =
        "The repository's saved access token can't be read with this key; enter it again.";
}
