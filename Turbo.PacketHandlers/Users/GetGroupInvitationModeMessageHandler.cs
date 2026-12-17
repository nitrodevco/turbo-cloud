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
/// Who may invite the player, for the groups window's settings.
/// </summary>
public class GetGroupInvitationModeMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<GetGroupInvitationModeMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        GetGroupInvitationModeMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var settings = await _grainFactory
            .GetPlayerSettingsGrain(ctx.PlayerId)
            .GetSettingsAsync(ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new GroupInvitationModeMessageComposer
                {
                    Result = GuildInvitationResultType.Success,
                    Mode = settings.GroupInvitationMode,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
