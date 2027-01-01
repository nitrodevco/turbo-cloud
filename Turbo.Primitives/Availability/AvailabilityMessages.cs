using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Texts;

namespace Turbo.Primitives.Availability;

/// <summary>
/// What a player is told when the hotel shuts down or restarts on them, in the hotel's own words:
/// a hotel text of the key wins over the default, so it can be reworded and translated. A
/// maintenance is told with the client's own opening hours alerts instead.
/// </summary>
public static class AvailabilityMessages
{
    public const string SHUTTING_DOWN = "hotel.shutting_down";
    public const string RESTARTING = "hotel.restarting";
    public const string UPDATING = "hotel.updating";

    private const string DEFAULT_SHUTTING_DOWN = "The hotel is shutting down.";
    private const string DEFAULT_RESTARTING =
        "The hotel is restarting. Please come back in a minute.";
    private const string DEFAULT_UPDATING =
        "The hotel restarts for an update. Please come back in a few minutes.";

    public static async Task<string> ShuttingDownAsync(
        IHotelTextProvider texts,
        CancellationToken ct
    ) => await texts.GetTextAsync(SHUTTING_DOWN, ct).ConfigureAwait(false) ?? DEFAULT_SHUTTING_DOWN;

    public static async Task<string> RestartingAsync(
        IHotelTextProvider texts,
        CancellationToken ct
    ) => await texts.GetTextAsync(RESTARTING, ct).ConfigureAwait(false) ?? DEFAULT_RESTARTING;

    /// <summary>What players are told while the hotel counts down to an update.</summary>
    public static async Task<string> UpdatingAsync(
        IHotelTextProvider texts,
        CancellationToken ct
    ) => await texts.GetTextAsync(UPDATING, ct).ConfigureAwait(false) ?? DEFAULT_UPDATING;
}
