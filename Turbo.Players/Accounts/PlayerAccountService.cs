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
            return NewPlayerResult.Refused(refused, NewPlayerRefusal.Name);

        if (!PlayerNames.IsAllowedByHotel(player.Name, namePolicy, wordFilter))
            return NewPlayerResult.Refused(PlayerNames.FILTERED, NewPlayerRefusal.Name);

        var name = player.Name.Trim();
        var motto = player.Motto?.Trim() ?? string.Empty;
        var figure = string.IsNullOrWhiteSpace(player.Figure)
            ? PlayerFigures.DefaultFor(player.Gender)
            : player.Figure.Trim();

        if (motto.Length > players.Value.MottoMaxLength)
            return NewPlayerResult.Refused(
                $"A motto is up to {players.Value.MottoMaxLength} characters.",
                NewPlayerRefusal.Motto
            );

        if (figure.Length > PlayerFigures.MAX_LENGTH)
            return NewPlayerResult.Refused(
                $"A figure is up to {PlayerFigures.MAX_LENGTH} characters.",
                NewPlayerRefusal.Figure
            );

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var key = PlayerNames.Key(name);

        // Another player's name, or one they keep reserved after a name change.
        if (await db.IsNameHeldAsync(key, ct).ConfigureAwait(false))
            return NewPlayerResult.Refused(
                $"There is already a player called {name}.",
                NewPlayerRefusal.Name
            );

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
            AccountPlayerEntityId = player.Account?.FirstPlayer.Value,
        };

        // Made while the new user flow is on: its steps wait for their first login. Another
        // avatar's name was chosen as it was made, and so was one typed on the site.
        if (onboarding.Value.Enabled)
        {
            entity.OnboardingNamePending =
                player.Account is null && player.Source != RegistrationSource.Site;
            entity.OnboardingRoomPending = true;
        }

        try
        {
            if (!await SaveAsync(db, entity, player.Account, ct).ConfigureAwait(false))
                return NewPlayerResult.Refused(
                    "The account has as many avatars as it may.",
                    NewPlayerRefusal.AccountFull
                );
        }
        catch (DbUpdateException)
        {
            // Taken between the look and the write: the name's unique index says so.
            return NewPlayerResult.Refused(
                $"There is already a player called {name}.",
                NewPlayerRefusal.Name
            );
        }

        logger.LogInformation("Created player {PlayerId} ({PlayerName})", entity.Id, name);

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

    /// <summary>Saves the new player; false when the account they are an avatar of is full.</summary>
    private async Task<bool> SaveAsync(
        TurboDbContext db,
        PlayerEntity entity,
        AvatarAccount? account,
        CancellationToken ct
    )
    {
        if (account is null)
        {
            db.Players.Add(entity);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            return true;
        }

        return await dbCtxFactory
            .InTransactionAsync(
                async tx =>
                {
                    // The account's first player, held until the commit, so two avatars made at
                    // once are counted one after the other.
                    var first = await tx
                        .Players.FromSqlRaw(
                            "SELECT * FROM players WHERE id = {0} FOR UPDATE",
                            account.FirstPlayer.Value
                        )
                        .OrderBy(x => x.Id)
                        .Select(x => x.Id)
                        .FirstOrDefaultAsync(ct)
                        .ConfigureAwait(false);

                    var avatars = await tx
                        .Players.CountAsync(
                            x => x.Id == first || x.AccountPlayerEntityId == first,
                            ct
                        )
                        .ConfigureAwait(false);

                    if (first == 0 || avatars >= account.MaxAvatars)
                        return UnitOfWork.Rollback(false);

                    tx.Players.Add(entity);

                    return UnitOfWork.Commit(true);
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
