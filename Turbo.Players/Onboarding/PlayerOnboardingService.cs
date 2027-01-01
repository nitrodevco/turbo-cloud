using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Extensions;
using Turbo.Players.Configuration;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Avatars;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.NameChange;
using Turbo.Primitives.Players.Onboarding;

namespace Turbo.Players.Onboarding;

/// <summary>
/// <see cref="IPlayerOnboardingService"/>. The steps still to do are the player's
/// <c>onboarding_*_pending</c> columns; the name rules are the sign-up's (<see cref="PlayerNames"/>
/// and the word filter) answered with Habbo's result codes.
/// </summary>
public sealed class PlayerOnboardingService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IGrainFactory grainFactory,
    IWordFilter wordFilter,
    IOptions<OnboardingConfig> config,
    IPlayerNamePolicy namePolicy,
    IPlayerNameChangeService nameChanges,
    IPlayerAvatarService avatars
) : IPlayerOnboardingService
{
    /// <summary>The words suggestions are made with when the hotel names none.</summary>
    private static readonly string[] DEFAULT_SUGGESTION_WORDS =
    [
        "Cool",
        "Star",
        "Pixel",
        "Sunny",
        "Purple",
        "Cyclone",
        "Bonsai",
        "Mushroom",
        "Mammoth",
        "Jellyfish",
        "Blizzard",
        "Boulder",
        "Comet",
        "Breeze",
        "Racer",
        "Smith",
    ];

    public async Task<ImmutableArray<short>> GetLoginActionsAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        var options = config.Value;

        if (!options.Enabled)
            return [];

        var steps = await ReadPendingAsync(playerId, ct).ConfigureAwait(false);

        if (steps is null)
            return [];

        var actions = ImmutableArray.CreateBuilder<short>();

        if (options.ChooseName && steps.Value.Name)
            actions.Add(IPlayerOnboardingService.CHOOSE_NAME);

        if (options.PickRoom && steps.Value.Room)
            actions.Add(IPlayerOnboardingService.PICK_ROOM);

        return actions.ToImmutable();
    }

    public async Task<NameCheck> CheckNameAsync(
        PlayerId playerId,
        string name,
        NameCheckPurpose purpose,
        CancellationToken ct
    )
    {
        name = name?.Trim() ?? string.Empty;

        if (Refusal(name) is { } refused)
            return new(refused, name, []);

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var namePending =
            config.Value.Enabled
            && await db
                .Players.AsNoTracking()
                .Where(x => x.Id == playerId.Value)
                .Select(x => x.OnboardingNamePending)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);

        var isOtherAvatars = purpose == NameCheckPurpose.FirstName && !namePending;

        // Another player's name or one they keep reserved. The player's own, either way, is
        // theirs to keep, but not to give to another avatar.
        var owner = await db.FindNameHolderAsync(PlayerNames.Key(name), ct).ConfigureAwait(false);

        if (owner is not null && (owner != playerId.Value || isOtherAvatars))
            return new(
                NameCheckResult.Taken,
                name,
                await SuggestAsync(db, name, ct).ConfigureAwait(false)
            );

        var mayTake = purpose switch
        {
            NameCheckPurpose.PaidChange => await nameChanges
                .MayChangeNowAsync(playerId, ct)
                .ConfigureAwait(false),
            NameCheckPurpose.FirstName => namePending
                || await avatars.MayCreateAsync(playerId, ct).ConfigureAwait(false),
            _ => namePending
                || await nameChanges.MayChangeNowAsync(playerId, ct).ConfigureAwait(false),
        };

        // As Habbo answers once the name is chosen: any free name is 6 to a player who has
        // nothing to take it for.
        return new(
            mayTake ? NameCheckResult.Available : NameCheckResult.ChangeNotAllowed,
            name,
            []
        );
    }

    public async Task<NameCheck> ChooseNameAsync(
        PlayerId playerId,
        string name,
        CancellationToken ct
    )
    {
        var check = await CheckNameAsync(playerId, name, NameCheckPurpose.OwnName, ct)
            .ConfigureAwait(false);

        if (check.Result != NameCheckResult.Available)
            return check;

        var result = await grainFactory
            .GetPlayerGrain(playerId)
            .ChooseNameAsync(check.Name, ct)
            .ConfigureAwait(false);

        return check with
        {
            Result = result,
        };
    }

    public async Task<bool> IsRoomPendingAsync(PlayerId playerId, CancellationToken ct) =>
        config.Value.Enabled
        && (await ReadPendingAsync(playerId, ct).ConfigureAwait(false))?.Room == true;

    public async Task<bool> CompleteRoomAsync(PlayerId playerId, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        // Conditional, so two picks at once make one room.
        var updated = await db
            .Players.Where(x => x.Id == playerId.Value && x.OnboardingRoomPending)
            .ExecuteUpdateAsync(up => up.SetProperty(x => x.OnboardingRoomPending, false), ct)
            .ConfigureAwait(false);

        return updated == 1;
    }

    public async Task<NoobnessLevelType> GetNoobnessLevelAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        var hours = config.Value.NewUserHours;

        if (hours <= 0)
            return NoobnessLevelType.NotNoob;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var since = DateTime.UtcNow.AddHours(-hours);
        var isNew = await db
            .Players.AsNoTracking()
            .AnyAsync(x => x.Id == playerId.Value && x.CreatedAt > since, ct)
            .ConfigureAwait(false);

        return isNew ? NoobnessLevelType.RealNoob : NoobnessLevelType.NotNoob;
    }

    private async Task<(bool Name, bool Room)?> ReadPendingAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var row = await db
            .Players.AsNoTracking()
            .Where(x => x.Id == playerId.Value)
            .Select(x => new { x.OnboardingNamePending, x.OnboardingRoomPending })
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        return row is null ? null : (row.OnboardingNamePending, row.OnboardingRoomPending);
    }

    /// <summary>What is wrong with the name as written, before looking anyone up.</summary>
    private NameCheckResult? Refusal(string name)
    {
        if (name.Length < PlayerNames.MIN_LENGTH)
            return NameCheckResult.TooShort;

        if (name.Length > PlayerNames.MAX_LENGTH)
            return NameCheckResult.TooLong;

        // Characters, a leading @, the hotel's blocked names and the word filter: Flash shows 4
        // as "not a very nice name".
        if (
            PlayerNames.Check(name) is not null
            || !PlayerNames.IsAllowedByHotel(name, namePolicy, wordFilter)
        )
            return NameCheckResult.NotAllowed;

        return null;
    }

    /// <summary>
    /// Free names made of the taken one and a word, as Habbo offers them ("HutchCyclone",
    /// "PurpleBill").
    /// </summary>
    private async Task<ImmutableArray<string>> SuggestAsync(
        TurboDbContext db,
        string name,
        CancellationToken ct
    )
    {
        var options = config.Value;
        var words = options.SuggestionWords.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

        if (words.Count == 0)
            words = [.. DEFAULT_SUGGESTION_WORDS];

        if (options.NameSuggestions <= 0)
            return [];

        var candidates = words
            .SelectMany(word => new[] { name + word, word + name })
            .Where(x => Refusal(x) is null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(_ => Random.Shared.Next())
            .ToList();

        var takenKeys = await db.FindHeldNameKeysAsync([.. candidates.Select(PlayerNames.Key)], ct)
            .ConfigureAwait(false);

        return
        [
            .. candidates
                .Where(x => !takenKeys.Contains(PlayerNames.Key(x)))
                .Take(options.NameSuggestions),
        ];
    }
}
