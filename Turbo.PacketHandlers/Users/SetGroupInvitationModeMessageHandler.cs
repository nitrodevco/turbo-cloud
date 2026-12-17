using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Users;

/// <summary>
/// Saves who may invite the player and says what is in force now, which unlocks the menu.
/// </summary>
public class SetGroupInvitationModeMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<SetGroupInvitationModeMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        SetGroupInvitationModeMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var settingsGrain = _grainFactory.GetPlayerSettingsGrain(ctx.PlayerId);
        var saved = await settingsGrain
            .SetGroupInvitationModeAsync(message.Mode, ct)
            .ConfigureAwait(false);
        var settings = await settingsGrain.GetSettingsAsync(ct).ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new GroupInvitationModeMessageComposer
                {
                    Result = saved
                        ? GuildInvitationResultType.Success
                        : GuildInvitationResultType.InvalidRequest,
                    Mode = settings.GroupInvitationMode,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
