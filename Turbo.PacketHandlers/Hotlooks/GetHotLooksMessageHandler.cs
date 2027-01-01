using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Turbo.Messages.Registry;
using Turbo.Players.Configuration;
using Turbo.Primitives.Messages.Incoming.Hotlooks;
using Turbo.Primitives.Messages.Outgoing.Hotlooks;
using Turbo.Primitives.Networking.Features;
using Turbo.Primitives.Players;

namespace Turbo.PacketHandlers.Hotlooks;

/// <summary>
/// The avatar editor's Hot Looks tab (Flash <c>HotLooksModel</c>): the hotel's looks
/// (<c>Turbo:Players:HotLooks</c>), at most as many as asked for. Client build 153 also starts a
/// new avatar from them and can make none of a gender it has no look for, so it is always sent
/// one of each.
/// </summary>
public class GetHotLooksMessageHandler(IOptions<PlayerConfig> playerConfig)
    : IMessageHandler<GetHotLooksMessage>
{
    private readonly PlayerConfig _playerConfig = playerConfig.Value;

    public async ValueTask HandleAsync(
        GetHotLooksMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var looks = _playerConfig
            .HotLooks.Where(x => !string.IsNullOrWhiteSpace(x.Figure))
            .Select(x => (x.Gender, x.Figure))
            .ToList();

        if (ctx.ClientFeatures.Contains(ClientFeatures.AVATAR_MANAGEMENT))
            looks = WithEachGenderFirst(looks);

        await ctx.SendComposerAsync(
                new HotLooksMessageComposer { Looks = [.. looks.Take(message.Amount)] },
                ct
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The looks with the first of each gender moved to the front, where no amount cuts it off; a
    /// gender the hotel has none for gets the look its players wear when none is given.
    /// </summary>
    private static List<(string Gender, string Figure)> WithEachGenderFirst(
        List<(string Gender, string Figure)> looks
    )
    {
        (string Gender, string Figure)[] first =
        [
            FirstOf("m", PlayerFigures.MALE),
            FirstOf("f", PlayerFigures.FEMALE),
        ];

        return [.. first, .. looks.Except(first)];

        (string Gender, string Figure) FirstOf(string gender, string fallback) =>
            looks.FirstOrDefault(
                x => string.Equals(x.Gender, gender, StringComparison.OrdinalIgnoreCase),
                (Gender: gender, Figure: fallback)
            );
    }
}
