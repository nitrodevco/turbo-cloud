using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Updates.Enums;
using Turbo.Primitives.Updates.Snapshots;

namespace Turbo.Primitives.Updates;

/// <summary>
/// The updater beside the server (<c>scripts/linux/deploy.sh</c>, <c>docs/linux-server.md</c>), which is another
/// process: an update stops this one. The two only leave each other files in <c>Turbo:Updates:Directory</c>. It
/// can be asked for a newer version of a part, never for which: the repositories and branches are root's to set.
/// </summary>
public interface IHotelUpdates
{
    /// <summary>What there is to update, what the updater does now, and how the last update ended.</summary>
    Task<HotelUpdatesSnapshot> StatusAsync(CancellationToken ct);

    /// <summary>
    /// Asks for the newest version of a part, for the staff member <paramref name="by"/>. With
    /// <paramref name="anyway"/> also when it would not load a plugin that is installed, or deletes data.
    /// </summary>
    Task<HotelUpdateRequestResult> UpdateAsync(
        HotelUpdatePart part,
        bool anyway,
        string by,
        CancellationToken ct
    );

    /// <summary>Asks the updater to look for something new.</summary>
    Task<HotelUpdateRequestResult> CheckAsync(CancellationToken ct);

    /// <summary>Sets which parts update by themselves, and when; false without an updater that listens.</summary>
    Task<bool> SetAutomaticAsync(HotelUpdateAutomaticSnapshot automatic, CancellationToken ct);

    /// <summary>The end of what an update wrote, or null for one that isn't kept any more.</summary>
    Task<string?> LogAsync(string name, CancellationToken ct);
}
