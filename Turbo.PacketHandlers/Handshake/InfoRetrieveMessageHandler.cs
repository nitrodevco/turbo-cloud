using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Players.Configuration;
using Turbo.Primitives.Messages.Incoming.Handshake;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Networking.Features;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Avatars;
using Turbo.Primitives.Players.NameChange;
using Turbo.Primitives.Players.Onboarding;

namespace Turbo.PacketHandlers.Handshake;

/// <summary>
/// The user object, asked for after login and, by client build 116, after a paid name change. A
/// session that named <see cref="ClientFeatures.PAID_NAME_CHANGE"/> is sent the name change offer
/// and the reserved names with it, which that client never asks for itself; one that named
/// <see cref="ClientFeatures.AVATAR_MANAGEMENT_STATE"/> whether it may use the avatar switcher.
/// </summary>
public class InfoRetrieveMessageHandler(
    IGrainFactory grainFactory,
    IOptions<PlayerConfig> playerConfig,
    IPlayerOnboardingService onboarding,
    IPlayerSafetyLockService safetyLock,
    IPlayerNameChangeService nameChanges,
    IPlayerAvatarService avatars
) : IMessageHandler<InfoRetrieveMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;
    private readonly PlayerConfig _playerConfig = playerConfig.Value;

    public async ValueTask HandleAsync(
        InfoRetrieveMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var player = _grainFactory.GetPlayerGrain(ctx.PlayerId);
        var snapshot = await player.GetSummaryAsync(ct).ConfigureAwait(false);
        // Habbo's nameChangeAllowed: true while the name step is still to do.
        var loginActions = await onboarding
            .GetLoginActionsAsync(ctx.PlayerId, ct)
            .ConfigureAwait(false);
        var safetyLocked = await safetyLock.IsLockedAsync(ctx.PlayerId, ct).ConfigureAwait(false);
        var readsAvatarState = ctx.ClientFeatures.Contains(ClientFeatures.AVATAR_MANAGEMENT_STATE);
        var avatarsAvailable =
            (readsAvatarState || ctx.ClientFeatures.Contains(ClientFeatures.AVATAR_MANAGEMENT))
            && await avatars.IsAvailableAsync(ctx.PlayerId, ct).ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new UserObjectMessage
                {
                    Player = snapshot,
                    MaxRespectPerDay = _playerConfig.MaxRespectPerDay,
                    NameChangeAllowed = loginActions.Contains(IPlayerOnboardingService.CHOOSE_NAME),
                    AccountSafetyLocked = safetyLocked,
                    AvatarManagementAvailable = avatarsAvailable,
                },
                ct
            )
            .ConfigureAwait(false);

        if (readsAvatarState)
            await ctx.SendComposerAsync(
                    new AvatarManagementStateMessageComposer
                    {
                        AvatarId = ctx.PlayerId,
                        IsAvailable = avatarsAvailable,
                    },
                    ct
                )
                .ConfigureAwait(false);

        if (!ctx.ClientFeatures.Contains(ClientFeatures.PAID_NAME_CHANGE))
            return;

        // A hotel with name changes off sends no offer, and the client says they are unavailable.
        if (await nameChanges.GetOfferAsync(ctx.PlayerId, ct).ConfigureAwait(false) is { } offer)
            await ctx.SendComposerAsync(
                    new PaidNameChangeOfferMessageComposer { Offer = offer },
                    ct
                )
                .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new ReservedNamesMessageComposer
                {
                    Names = await nameChanges
                        .GetReservedNamesAsync(ctx.PlayerId, ct)
                        .ConfigureAwait(false),
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
