using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Guilds;

/// <summary>The lists of the client's groups window.</summary>
public interface IGuildOverviewService
{
    /// <summary>
    /// A page of one list as the player sees it, those whose name contains
    /// <paramref name="query"/>. Null when there is no such list or page, or the page is larger
    /// than the hotel answers.
    /// </summary>
    public Task<GuildOverviewPageSnapshot?> GetPageAsync(
        PlayerId playerId,
        GuildOverviewCategoryType category,
        int pageIndex,
        int pageSize,
        string query,
        CancellationToken ct
    );
}
