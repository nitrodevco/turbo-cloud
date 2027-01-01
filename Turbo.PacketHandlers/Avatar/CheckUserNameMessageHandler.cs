using System.Threading;
using System.Threading.Tasks;
using Turbo.Messages.Registry;
using Turbo.Primitives.Messages.Incoming.Avatar;
using Turbo.Primitives.Messages.Outgoing.Avatar;
using Turbo.Primitives.Networking.Features;
using Turbo.Primitives.Players.Onboarding;

namespace Turbo.PacketHandlers.Avatar;

/// <summary>
/// A name box asking whether a name is free: the new user flow's, the avatar switcher's or the
/// paid name change's. Client build 153 says when it is the last; an older one never has an
/// avatar switcher.
/// </summary>
public class CheckUserNameMessageHandler(IPlayerOnboardingService onboarding)
    : IMessageHandler<CheckUserNameMessage>
{
    public async ValueTask HandleAsync(
        CheckUserNameMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var purpose =
            message.IsPaidChange ? NameCheckPurpose.PaidChange
            : ctx.ClientFeatures.Contains(ClientFeatures.AVATAR_MANAGEMENT)
                ? NameCheckPurpose.FirstName
            : NameCheckPurpose.OwnName;
        var check = await onboarding
            .CheckNameAsync(ctx.PlayerId, message.Name, purpose, ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new CheckUserNameResultMessageComposer
                {
                    Result = check.Result,
                    Name = check.Name,
                    Suggestions = check.Suggestions,
                    IsPaidChange = message.IsPaidChange,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
