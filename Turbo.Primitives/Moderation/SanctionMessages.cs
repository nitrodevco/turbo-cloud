using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Messages.Outgoing.Moderation;
using Turbo.Primitives.Moderation.Snapshots;
using Turbo.Primitives.Texts;

namespace Turbo.Primitives.Moderation;

/// <summary>
/// What a banned player is told, in the hotel's own words. The text is a hotel text
/// (<c>moderation.ban.message</c> for a ban with an end, <c>moderation.ban.message.permanent</c>
/// for one without), so a hotel can reword and translate it; <c>%0%</c> is the reason and
/// <c>%1%</c> when it ends.
/// </summary>
public static class SanctionMessages
{
    public const string BAN_MESSAGE = "moderation.ban.message";
    public const string BAN_MESSAGE_PERMANENT = "moderation.ban.message.permanent";

    private const string DEFAULT_BAN_MESSAGE =
        "You are banned from the hotel until %1%. Reason: %0%";
    private const string DEFAULT_BAN_MESSAGE_PERMANENT =
        "You are banned from the hotel. Reason: %0%";

    public static async Task<string> BanMessageAsync(
        PlayerSanctionSnapshot ban,
        IHotelTextProvider texts,
        CancellationToken ct
    )
    {
        var permanent = ban.ExpiresAtUtc is null;
        var key = permanent ? BAN_MESSAGE_PERMANENT : BAN_MESSAGE;
        var text = await texts.GetTextAsync(key, ct).ConfigureAwait(false)
            ?? (permanent ? DEFAULT_BAN_MESSAGE_PERMANENT : DEFAULT_BAN_MESSAGE);

        return text.Replace("%0%", ban.Reason, StringComparison.Ordinal)
            .Replace(
                "%1%",
                ban.ExpiresAtUtc?.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)
                    ?? string.Empty,
                StringComparison.Ordinal
            );
    }

    /// <summary>
    /// What a player who logs in while banned is told. Until a date, it is the hotel's own text
    /// when it has one, with the client to put the end where <c>%1%</c> was in the player's own
    /// time, else the client's own wording. That wording has only an empty line for a ban without
    /// an end, so for one the text is always the hotel's.
    /// </summary>
    public static async Task<BanInfoMessageComposer> BanInfoAsync(
        PlayerSanctionSnapshot ban,
        IHotelTextProvider texts,
        DateTime nowUtc,
        CancellationToken ct
    )
    {
        if (ban.ExpiresAtUtc is not { } endsAt)
            return new()
            {
                Reason = ban.Reason,
                SecondsLeft = BanInfoMessageComposer.NO_END,
                Text = await BanMessageAsync(ban, texts, ct).ConfigureAwait(false),
            };

        var text = await texts.GetTextAsync(BAN_MESSAGE, ct).ConfigureAwait(false);

        return new()
        {
            Reason = ban.Reason,
            SecondsLeft = (int)
                Math.Clamp(Math.Ceiling((endsAt - nowUtc).TotalSeconds), 0, int.MaxValue),
            Text = text?.Replace("%0%", ban.Reason, StringComparison.Ordinal)
                .Replace("%1%", BanInfoMessageComposer.EXPIRY_DATE, StringComparison.Ordinal)
                ?? string.Empty,
        };
    }
}
