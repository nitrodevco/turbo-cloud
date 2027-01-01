using System;
using System.Collections.Frozen;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Context;
using Turbo.Players.Configuration;
using Turbo.Primitives.Authentication;
using Turbo.Primitives.Figures;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Avatars;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Players.Avatars;

/// <summary>
/// <see cref="IPlayerAvatarService"/>. An avatar is made as any new player is
/// (<see cref="IPlayerAccountService"/>: the name rules, the registration policies, the limit);
/// a switch is a login ticket, so the login it ends in is checked as any other.
/// </summary>
public sealed class PlayerAvatarService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<PlayerConfig> config,
    IGrainFactory grainFactory,
    IPlayerAccountService accounts,
    ILoginTicketService tickets,
    ISanctionService sanctions,
    IFigureDataProvider figureData,
    ILogger<PlayerAvatarService> logger
) : IPlayerAvatarService
{
    /// <summary>
    /// A player as an account sees them: <paramref name="AccountId"/> is the id of the player it
    /// began with, and <paramref name="IsAvailable"/> what
    /// <see cref="IPlayerAvatarService.IsAvailableAsync"/> answers.
    /// </summary>
    private readonly record struct Member(int AccountId, bool IsAvailable);

    public async Task<bool> IsAvailableAsync(PlayerId playerId, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await ReadAsync(db, playerId, ct).ConfigureAwait(false) is { IsAvailable: true };
    }

    public async Task<bool> MayCreateAsync(PlayerId playerId, CancellationToken ct) =>
        (await GetRosterAsync(playerId, ct).ConfigureAwait(false)).CreatableSlots > 0;

    public async Task<AvatarRosterSnapshot> GetRosterAsync(PlayerId playerId, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        if (await ReadAsync(db, playerId, ct).ConfigureAwait(false) is not { } member)
            return new AvatarRosterSnapshot
            {
                Avatars = [],
                CreatableSlots = 0,
                EmptySlots = 0,
            };

        var avatars = await db
            .Players.AsNoTracking()
            .Where(x => x.Id == member.AccountId || x.AccountPlayerEntityId == member.AccountId)
            .OrderBy(x => x.Id)
            .Select(x => new AccountAvatarSnapshot
            {
                Id = x.Id,
                Name = x.Name,
                Figure = x.Figure,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var free = Math.Max(0, config.Value.Avatars.MaxPerAccount - avatars.Count);

        return new AvatarRosterSnapshot
        {
            Avatars = [.. avatars],
            CreatableSlots = member.IsAvailable ? free : 0,
            EmptySlots = member.IsAvailable ? 0 : free,
        };
    }

    public async Task<NewAvatarResult> CreateAsync(
        PlayerId playerId,
        NewAvatar avatar,
        string address,
        CancellationToken ct
    )
    {
        // Before anything is looked up by what was asked for; the limit is held where it is made.
        if (!await MayCreateAsync(playerId, ct).ConfigureAwait(false))
            return NewAvatarResult.Failed(CreateAvatarFailureType.OutOfSlots);

        if (await FitFigureAsync(avatar, ct).ConfigureAwait(false) is not { } look)
            return NewAvatarResult.Failed(CreateAvatarFailureType.InvalidFigure);

        var made = await accounts
            .CreateAsync(
                new NewPlayer(avatar.Name, null, look.Gender, look.Figure)
                {
                    Source = RegistrationSource.Avatar,
                    RemoteAddress = address,
                    Account = new AvatarAccount(
                        await AccountOfAsync(playerId, ct).ConfigureAwait(false),
                        config.Value.Avatars.MaxPerAccount
                    ),
                },
                ct
            )
            .ConfigureAwait(false);

        if (made.Created is not { } created)
            return NewAvatarResult.Failed(
                made.Refusal switch
                {
                    NewPlayerRefusal.Name => CreateAvatarFailureType.InvalidName,
                    NewPlayerRefusal.Figure => CreateAvatarFailureType.InvalidFigure,
                    NewPlayerRefusal.AccountFull => CreateAvatarFailureType.OutOfSlots,
                    _ => CreateAvatarFailureType.Refused,
                }
            );

        logger.LogInformation(
            "Player {PlayerId} made avatar {AvatarId} in their account",
            playerId,
            created
        );

        if (!avatar.IsProfilePublic)
            await HideProfileAsync(created, ct).ConfigureAwait(false);

        return NewAvatarResult.Done(
            new AccountAvatarSnapshot
            {
                Id = created,
                Name = avatar.Name.Trim(),
                Figure = look.Figure,
            }
        );
    }

    public async Task<AvatarSwitch> SwitchAsync(
        PlayerId playerId,
        string avatarId,
        string address,
        CancellationToken ct
    )
    {
        if (!await IsAvailableAsync(playerId, ct).ConfigureAwait(false))
            return AvatarSwitch.Refused(SwitchAvatarStatusType.NotAvailable);

        // The list is the player's own account, so an id from anywhere else is never in it.
        var roster = await GetRosterAsync(playerId, ct).ConfigureAwait(false);

        if (
            !int.TryParse(avatarId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || id == playerId.Value
            || !roster.Avatars.Any(x => x.Id.Value == id)
        )
            return AvatarSwitch.Refused(SwitchAvatarStatusType.NotFound);

        if (await sanctions.GetActiveBanAsync(id, ct).ConfigureAwait(false) is not null)
            return AvatarSwitch.Refused(SwitchAvatarStatusType.Banned);

        var issued = await tickets
            .IssueAsync(
                id,
                TimeSpan.FromMinutes(config.Value.Avatars.TicketMinutes),
                reusable: false,
                address,
                ct
            )
            .ConfigureAwait(false);

        return AvatarSwitch.To(issued.Ticket);
    }

    /// <summary>The player's account and standing; null when there is no such player.</summary>
    private async Task<Member?> ReadAsync(
        TurboDbContext db,
        PlayerId playerId,
        CancellationToken ct
    )
    {
        var row = await db
            .Players.AsNoTracking()
            .Where(x => x.Id == playerId.Value)
            .Select(x => new
            {
                AccountId = x.AccountPlayerEntityId ?? x.Id,
                x.IsSystemAccount,
                x.SafetyLocked,
            })
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        return row is null
            ? null
            : new Member(
                row.AccountId,
                config.Value.Avatars.Enabled && !row.IsSystemAccount && !row.SafetyLocked
            );
    }

    private async Task<PlayerId> AccountOfAsync(PlayerId playerId, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return (await ReadAsync(db, playerId, ct).ConfigureAwait(false))?.AccountId ?? playerId;
    }

    /// <summary>
    /// The look as a player with no club and no clothing of their own may wear it; null when it
    /// isn't one.
    /// </summary>
    private async Task<(AvatarGenderType Gender, string Figure)?> FitFigureAsync(
        NewAvatar avatar,
        CancellationToken ct
    )
    {
        var figure = avatar.Figure.Trim();

        if (
            avatar.Gender is not ("M" or "F")
            || figure.Length > PlayerFigures.MAX_LENGTH
            || !FigureRules.SetIdsOf(figure).Any()
        )
            return null;

        var gender = AvatarGenderTypeExtensions.FromLegacyString(avatar.Gender);
        var data = await figureData.GetAsync(ct).ConfigureAwait(false);

        return (gender, FigureRules.Fit(data, figure, gender, 0, FrozenSet<int>.Empty));
    }

    private async Task HideProfileAsync(PlayerId avatarId, CancellationToken ct)
    {
        try
        {
            await grainFactory
                .GetPlayerSettingsGrain(avatarId)
                .SetProfileHiddenAsync(true, ct)
                .ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The avatar is made; a refusal now would have the player make it again.
            logger.LogWarning(e, "Could not hide the profile of new avatar {AvatarId}", avatarId);
        }
    }
}
