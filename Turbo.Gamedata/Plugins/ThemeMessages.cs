using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Messages;

namespace Turbo.Gamedata.Plugins;

/// <summary>
/// A player's choice of theme from the client's settings (<c>docs/plugin-data.md</c>, "Who gets
/// which theme"): a key of a theme they may choose, empty for the hotel's default. Not Habbo's: a
/// Turbo named message (<c>docs/plugin-messages.md</c>).
/// </summary>
[PluginMessage("turbo.theme.choose")]
public sealed record ChooseTheme(string Key) : IPluginMessage;

/// <summary>
/// What came of a <see cref="ChooseTheme"/>: the choice kept, or why not. A kept choice is followed by
/// the player's new look (<see cref="ThemeChanged"/>), which the client draws with no reload.
/// </summary>
[PluginMessage("turbo.theme.chosen")]
public sealed record ThemeChosen(string Key, bool Ok, string Message) : IPluginMessage;

/// <summary>
/// The player's look changed (<c>docs/plugin-data.md</c>, "Live reload"): the theme they draw now
/// (empty: the hotel's default), the look's revision, and where its variables are read
/// (<c>theme/live/&lt;revision&gt;</c> under the gamedata's address). The client draws it with no reload.
/// </summary>
[PluginMessage("turbo.theme.changed")]
public sealed record ThemeChanged(string Theme, string Revision, string Url) : IPluginMessage;

/// <summary>
/// Keeps a player's choice of theme (<see cref="IThemeAudiences.ChooseAsync"/>), says what came of
/// it, and sends a kept one's look (<see cref="IThemeLiveReload.SendLookAsync"/>): the login used up
/// the page's ticket (a reusable one aside), so the client cannot reload to draw it.
/// </summary>
public sealed class ChooseThemeHandler(IThemeAudiences themes, IThemeLiveReload live)
    : IPluginMessageHandler<ChooseTheme>
{
    public async ValueTask HandleAsync(
        ChooseTheme message,
        PluginMessageContext ctx,
        CancellationToken ct
    )
    {
        try
        {
            await themes.ChooseAsync(ctx.PlayerId, message.Key, ct).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            await ctx.ReplyAsync(new ThemeChosen(message.Key, false, ex.Message), ct)
                .ConfigureAwait(false);

            return;
        }

        await ctx.ReplyAsync(new ThemeChosen(message.Key, true, string.Empty), ct)
            .ConfigureAwait(false);
        await live.SendLookAsync(ctx.PlayerId, ct).ConfigureAwait(false);
    }
}
