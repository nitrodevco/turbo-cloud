using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Users;

/// <summary>
/// "Invite to group" in the info stand of somebody in the group's homeroom. Both have to be in it:
/// that is what lets the invitation past the invited player's settings.
/// </summary>
public class InviteRoomUserToGroupMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<InviteRoomUserToGroupMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        InviteRoomUserToGroupMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var guild =
            ctx.RoomId > 0
                ? await _grainFactory
                    .GetGuildDirectoryGrain()
                    .GetGuildOfRoomAsync(ctx.RoomId, ct)
                    .ConfigureAwait(false)
                : null;

        GuildInvitationResultType result;

        if (message.PlayerId <= 0)
            result = GuildInvitationResultType.InvalidRequest;
        else if (guild is null)
            result = GuildInvitationResultType.UnavailableInRoom;
        else if (
            (
                await _grainFactory
                    .GetPlayerPresenceGrain(message.PlayerId)
                    .GetActiveRoomAsync(ct)
                    .ConfigureAwait(false)
            ).RoomId != ctx.RoomId
        )
            result = GuildInvitationResultType.Unavailable;
        else
            result = await _grainFactory
                .GetGuildGrain(guild.GuildId)
                .InviteAsync(ctx.PlayerId, message.PlayerId, GuildInvitationSourceType.Homeroom, ct)
                .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new GroupInviteResultMessageComposer
                {
                    GuildId = guild?.GuildId ?? GuildId.Parse(0),
                    PlayerId = message.PlayerId,
                    Result = result,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
