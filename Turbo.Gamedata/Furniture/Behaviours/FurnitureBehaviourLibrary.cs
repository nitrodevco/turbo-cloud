using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Gamedata.Furniture.Behaviours;

/// <summary>
/// What furni do, by the plugins whose content is installed
/// (<see cref="FurnitureBehaviourContentSection"/>), read from their folders and kept until
/// content is installed or taken back, and by what the server knows of Habbo's furni beneath them.
/// The furni library asks it what a furni does as it makes a definition, sets a logic or names the
/// logic a definition should run, so a crafting table arrives with its recipes, a pack's own table
/// included. On a host without the plugin system, and on a hotel with no such pack, it is the
/// server's own alone (<see cref="FurnitureBehaviourSet.BuiltIn"/>).
/// </summary>
internal sealed class FurnitureBehaviourLibrary(IInstalledPluginContent? installed = null)
{
    private Read? _read;

    /// <summary>Changes when the behaviours may have: what is worked out from them is kept until then.</summary>
    public long Revision => installed?.Revision ?? 0;

    public async Task<FurnitureBehaviourSet> GetAsync(CancellationToken ct)
    {
        if (installed is null)
            return FurnitureBehaviourSet.BuiltIn;

        // Taken before the read: content installed meanwhile is read again next time.
        var revision = installed.Revision;

        if (_read is { } read && read.Revision == revision)
            return read.Set;

        var set = new FurnitureBehaviourSet(
            (
                await installed
                    .ItemsAsync(FurnitureBehaviourContentSection.NAME, ct)
                    .ConfigureAwait(false)
            ).Select(x => FurnitureBehaviourContentSection.BehaviourOf(x.Value))
        );

        _read = new Read(revision, set);

        return set;
    }

    private sealed record Read(long Revision, FurnitureBehaviourSet Set);
}
