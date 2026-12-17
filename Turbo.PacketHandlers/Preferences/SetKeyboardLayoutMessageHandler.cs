using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Preferences;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Preferences;

/// <summary>
/// Saves the keyboard the player chose in the settings window, which comes back in
/// <c>AccountPreferences</c> at login.
/// </summary>
public class SetKeyboardLayoutMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<SetKeyboardLayoutMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        SetKeyboardLayoutMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        await _grainFactory
            .GetPlayerSettingsGrain(ctx.PlayerId)
            .SetKeyboardLayoutAsync(message.Layout, ct)
            .ConfigureAwait(false);
    }
}
