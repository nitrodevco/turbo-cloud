using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Users;

/// <summary>What a player is sent once they are in a group, by joining it or by an invitation.</summary>
internal static class JoinedGroupExtensions
{
    /// <summary>
    /// Habbo answers a join with the joiner's groups and the group's details, then wears the
    /// group if they wore none and says their profile changed (official client capture
    /// 2026-10-13 20:55 and 21:07, both joins: WiredPermissions, RaidProtectionCapability,
    /// GuildMemberships, HabboGroupDetails with favourite still false, HabboGroupBadges,
    /// FavoriteMembershipUpdate, ExtendedProfileChanged). The rights come from the homeroom,
    /// the badge from the room they stand in. The details redraw the join button the window
    /// disabled when it was clicked (GroupDetailsCtrl.as:175).
    /// </summary>
    public static async Task SendJoinedGroupAsync(
        this MessageContext ctx,
        IGrainFactory grainFactory,
        GuildId guildId,
        CancellationToken ct
    )
    {
        var playerGuilds = grainFactory.GetPlayerGuildGrain(ctx.PlayerId);
        var guilds = await playerGuilds.GetMembershipsAsync(ct).ConfigureAwait(false);

        await ctx.SendComposerAsync(new GuildMembershipsMessageComposer { Guilds = guilds }, ct)
            .ConfigureAwait(false);
        await ctx.SendHabboGroupDetailsAsync(grainFactory, guildId, false, ct)
            .ConfigureAwait(false);
        await playerGuilds.WearIfNoneAsync(guildId, ct).ConfigureAwait(false);

        // Through the player's presence, not the session: it follows the room's badge messages,
        // which the wear only told the room to send (IPlayerPresenceGrain.HoldForRoomAsync).
        await grainFactory
            .SendComposerToPlayerAsync(
                ctx.PlayerId,
                new ExtendedProfileChangedMessageComposer { UserId = ctx.PlayerId.Value },
                ct
            )
            .ConfigureAwait(false);
    }
}
