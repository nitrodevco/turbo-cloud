using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Database.Entities.Players;
using Turbo.Database.Extensions;
using Turbo.Events;
using Turbo.Players.Configuration;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Events;
using Turbo.Primitives.Policies;

namespace Turbo.Players.Accounts;

/// <summary>
/// <see cref="IPlayerAccountService"/>: a <c>players</c> row, the name checked by
/// <see cref="PlayerNames"/> and free whatever its case, as the hotel's lookups treat it, then
/// the hotel's registration policies (<see cref="IRegistrationPolicy"/>). Every refusal raises
/// <see cref="PlayerRegistrationFailedEvent"/>, every player made <see cref="PlayerRegisteredEvent"/>.
/// </summary>
public sealed class PlayerAccountService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOwnerBootstrap owner,
    IWordFilter wordFilter,
    IOptions<OnboardingConfig> onboarding,
    IOptions<PlayerConfig> players,
    IPlayerNamePolicy namePolicy,
    ILogger<IPlayerAccountService> logger,
    EventSystem? events = null,
    IGamePolicies? policies = null
) : IPlayerAccountService
{
    public async Task<NewPlayerResult> CreateAsync(NewPlayer player, CancellationToken ct)
    {
        var made = await MakeAsync(player, ct).ConfigureAwait(false);

        if (made.Created is null)
            events?.PublishCommitted(
                new PlayerRegistrationFailedEvent
                {
                    Name = player.Name,
                    Reason = made.Error ?? string.Empty,
                    Source = player.Source,
                    RemoteAddress = player.RemoteAddress,
                }
            );

        return made;
    }

    private async Task<NewPlayerResult> MakeAsync(NewPlayer player, CancellationToken ct)
    {
        if (PlayerNames.Check(player.Name) is { } refused)
            return NewPlayerResult.Refused(refused);

        if (!PlayerNames.IsAllowedByHotel(player.Name, namePolicy, wordFilter))
            return NewPlayerResult.Refused(PlayerNames.FILTERED);

        var name = player.Name.Trim();
        var motto = player.Motto?.Trim() ?? string.Empty;
        var figure = string.IsNullOrWhiteSpace(player.Figure)
            ? PlayerFigures.DefaultFor(player.Gender)
            : player.Figure.Trim();

        if (motto.Length > players.Value.MottoMaxLength)
            return NewPlayerResult.Refused(
                $"A motto is up to {players.Value.MottoMaxLength} characters."
            );

        if (figure.Length > PlayerFigures.MAX_LENGTH)
            return NewPlayerResult.Refused(
                $"A figure is up to {PlayerFigures.MAX_LENGTH} characters."
            );

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var key = PlayerNames.Key(name);

        // Another player's name, or one they keep reserved after a name change.
        if (await db.IsNameHeldAsync(key, ct).ConfigureAwait(false))
            return NewPlayerResult.Refused($"There is already a player called {name}.");

        // The hotel's plugins have the last word: an address's cap, a look of their own.
        if (policies is not null)
        {
            var decision = await policies
                .DecideRegistrationAsync(
                    new RegistrationRequest(
                        name,
                        motto,
                        figure,
                        player.Gender,
                        player.Source,
                        player.RemoteAddress
                    ),
                    ct
                )
                .ConfigureAwait(false);

            if (!decision.Allowed)
                return NewPlayerResult.Refused(
                    decision.Reason ?? "New accounts can't be made right now."
                );
        }

        var entity = new PlayerEntity
        {
            Name = name,
            Motto = motto,
            Figure = figure,
            Gender = player.Gender,
            PlayerStatus = PlayerStatusType.Offline,
        };

        // Made while the new user flow is on: its steps wait for their first login.
        if (onboarding.Value.Enabled)
        {
            entity.OnboardingNamePending = true;
            entity.OnboardingRoomPending = true;
        }

        db.Players.Add(entity);

        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Taken between the look and the write: the name's unique index says so.
            return NewPlayerResult.Refused($"There is already a player called {name}.");
        }

        logger.LogInformation("Created player {PlayerId} ({PlayerName})", entity.Id, name);

        await owner.PlayerCreatedAsync(new PlayerId(entity.Id), name, ct).ConfigureAwait(false);

        events?.PublishCommitted(
            new PlayerRegisteredEvent
            {
                PlayerId = new PlayerId(entity.Id),
                Name = name,
                Source = player.Source,
                RemoteAddress = player.RemoteAddress,
            }
        );

        return NewPlayerResult.Done(entity.Id);
    }
}
