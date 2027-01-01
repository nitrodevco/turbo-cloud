using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Updates.Enums;
using Turbo.Primitives.Updates.Snapshots;

namespace Turbo.Primitives.Updates;

/// <summary>
/// The updater beside the server (<c>scripts/linux/deploy.sh</c>, <c>docs/linux-server.md</c>), which is another
/// process: an update stops this one. The two only leave each other files in <c>Turbo:Updates:Directory</c>. It
/// can be asked for the newest version of the hotel, never for another: the repositories and branches are root's to
/// set. The server, the admin panel and the website are one version together; the client is the server's own to build
/// (<c>docs/client-releases.md</c>).
/// </summary>
public interface IHotelUpdates
{
    /// <summary>What there is to update, what the updater does now, and how the last update ended.</summary>
    Task<HotelUpdatesSnapshot> StatusAsync(CancellationToken ct);

    /// <summary>
    /// Asks for the newest version, for the staff member <paramref name="by"/>. With
    /// <paramref name="anyway"/> also when it would not load a plugin that is installed, or deletes data.
    /// </summary>
    Task<HotelUpdateRequestResult> UpdateAsync(bool anyway, string by, CancellationToken ct);

    /// <summary>Asks the updater to look for something new.</summary>
    Task<HotelUpdateRequestResult> CheckAsync(CancellationToken ct);

    /// <summary>Sets whether the hotel updates by itself, and when; false without an updater that listens.</summary>
    Task<bool> SetAutomaticAsync(HotelUpdateAutomaticSnapshot automatic, CancellationToken ct);

    /// <summary>The end of what an update wrote, or null for one that isn't kept any more.</summary>
    Task<string?> LogAsync(string name, CancellationToken ct);
}
