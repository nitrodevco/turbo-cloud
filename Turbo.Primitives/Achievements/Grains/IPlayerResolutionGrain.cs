using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Achievements.Snapshots;

namespace Turbo.Primitives.Achievements.Grains;

/// <summary>
/// The resolutions a player made on their achievement resolution furni: an achievement to reach
/// the next level of before a deadline. The furni only tells it things and is told back what to
/// show (<c>ShowResolutionInteraction</c>); the windows are sent from here.
/// </summary>
public interface IPlayerResolutionGrain : IGrainWithIntegerKey
{
    /// <summary>Opens the furni for its owner: the achievements to pick from, or how far its resolution is.</summary>
    Task OpenAsync(ResolutionFurniSnapshot furni, CancellationToken ct);

    /// <summary>Makes a resolution on a furni that has none: the next level of the achievement picked.</summary>
    Task MakeAsync(ResolutionFurniSnapshot furni, int achievementId, CancellationToken ct);

    /// <summary>Drops the resolution a furni runs, so another can be made on it.</summary>
    Task ResetAsync(ResolutionFurniSnapshot furni, CancellationToken ct);

    /// <summary>Tells the furni what has become of its resolution: it was placed, its room loaded, or its time is up.</summary>
    Task SettleAsync(ResolutionFurniSnapshot furni, CancellationToken ct);

    /// <summary>The player completed a level of this achievement, which may be what a resolution waits for.</summary>
    Task OnLevelCompletedAsync(int achievementId, CancellationToken ct);
}
