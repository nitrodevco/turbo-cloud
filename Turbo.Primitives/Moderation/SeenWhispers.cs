using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Texts;

namespace Turbo.Primitives.Moderation;

/// <summary>
/// How a whisper to somebody else reads to a holder of <c>chat.whisper.view_any</c>: who it was
/// to, then what was said. The wording is a hotel text (<c>chat.whisper.seen</c>), so a hotel can
/// reword and translate it; <c>%0%</c> is who it was to and <c>%1%</c> the line.
/// </summary>
public static class SeenWhispers
{
    public const string SEEN = "chat.whisper.seen";

    private const string DEFAULT_SEEN = "To %0%: %1%";

    public static async Task<string> GetFormatAsync(
        IHotelTextProvider texts,
        CancellationToken ct
    ) => await texts.GetTextAsync(SEEN, ct).ConfigureAwait(false) ?? DEFAULT_SEEN;

    public static string Format(string format, string addressee, string text) =>
        format
            .Replace("%0%", addressee, StringComparison.Ordinal)
            .Replace("%1%", text, StringComparison.Ordinal);
}
