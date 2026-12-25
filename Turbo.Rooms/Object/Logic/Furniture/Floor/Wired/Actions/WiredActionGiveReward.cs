using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// Hands the selected users a prize. Params: how often one user may claim (once, or once per
/// N days / hours / minutes), unique mode (every prize at most once per user), the total prize
/// limit (zero: none) and N. The string param lists prizes as "type,code,probability" joined
/// by semicolons: type 0 is a badge code, type 1 a furniture definition name. Claims are kept
/// on the box so limits survive a room reload.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class WiredActionGiveReward(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "wf_act_give_reward";

    // The reward limit input is NumberInputParam(1, 1, 1000); "n =" takes four digits
    // (TextInputParam("1", 4, null, 60, "0-9")), so every n from 1 to 9999 can be saved
    // (actiontypes/GiveReward.as:123,133, AS3 WIN63-202610201032).
    private const int TOTAL_LIMIT_MAX = 1000;
    private const int INTERVAL_AMOUNT_MAX = 9999;

    // A prize as the editor writes it, "type,code,probability": 0 or 1, a code of up to 100
    // characters, a probability of up to 3 digits (habbo-js actiontypes/GiveReward.js
    // getRewardData, uibuilder/presets/combinations/RewardRowPreset.js:16-17).
    private const int REWARD_MAX_LENGTH = 1 + 1 + 100 + 1 + 3;

    public override int WiredCode => (int)WiredActionType.GIVE_REWARD;

    /// <summary>
    /// Every prize the editor takes (<c>WiredConfig.MaxRewardsPerBox</c>, 20 as in
    /// <c>GiveReward.MAX_REWARDS</c>) at its longest, joined by semicolons: 2139 characters, so
    /// a full editor save is stored whole.
    /// </summary>
    protected override int GetStringParamMaxLength() =>
        WiredConfig.MaxRewardsPerBox * (REWARD_MAX_LENGTH + 1) - 1;

    /// <summary>
    /// Rewards are badges and furniture created from nothing, so a room owner must never be
    /// able to configure them: only hotel staff acting in the room may save this box.
    /// </summary>
    public override RoomControllerType MinimumControllerLevelToSave => RoomControllerType.Moderator;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredEnumParamRule<WiredRewardIntervalType>(WiredRewardIntervalType.Once),
            new WiredBoolParamRule(false),
            new WiredRangeParamRule(0, TOTAL_LIMIT_MAX, 0),
            new WiredRangeParamRule(1, INTERVAL_AMOUNT_MAX, 1),
        ];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    /// <summary>
    /// A prize naming furniture the hotel does not have is refused, the unknown names listed
    /// (<c>wiredfurni.error.invalid_reward_products</c> "The following products/badges do not
    /// exist: %products%"; when Habbo sends it is inferred from the text). Badge codes are not
    /// checked: any code can be given.
    /// </summary>
    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        var unknown = ParseRewards(update.StringParam)
            .Where(x =>
                x.Type == WiredRewardType.Product
                && DefinitionProvider.TryGetDefinitionByName(x.Code) is null
            )
            .Select(x => x.Code)
            .Distinct()
            .ToList();

        return unknown.Count > 0
            ? throw new WiredSaveRefusedException(
                WiredSaveErrors.INVALID_REWARD_PRODUCTS,
                ("products", string.Join(", ", unknown))
            )
            : base.ApplyWiredUpdateAsync(ctx, update, ct);
    }

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var rewards = ParseRewards(_wiredData.StringParam);

        if (rewards.Count == 0)
            return false;

        var players = GetPlayers(ctx.GetSelection(this));

        if (players.Count == 0)
            return false;

        var claims = LoadClaims();
        var interval = GetIntParamOrDefault(0, WiredRewardIntervalType.Once);
        var unique = GetIntParamOrDefault(1, false);
        var prizeLimit = GetIntParamOrDefault(2, 0);
        var intervalCount = GetIntParamOrDefault(3, 1);
        var now = UtcNow.ToUnixTimeSeconds();
        var given = false;

        foreach (var player in players)
        {
            var totalClaims = claims.Values.Sum(x => x.Count);

            if (prizeLimit > 0 && totalClaims >= prizeLimit)
            {
                Notify(player, WiredRewardResultType.LimitReached);

                continue;
            }

            claims.TryGetValue(player.PlayerId, out var claim);
            claim ??= new WiredRewardClaim();

            if (!IsIntervalOpen(claim, interval, intervalCount, now))
            {
                Notify(player, WiredRewardResultType.RewardAlreadyReceived);

                continue;
            }

            var reward = PickReward(rewards, unique, claim);

            if (reward is null)
            {
                Notify(
                    player,
                    unique
                        ? WiredRewardResultType.RewardAlreadyReceived
                        : WiredRewardResultType.ProbabilityMissed
                );

                continue;
            }

            // Claimed and written before the prize is granted: the prize is written at once by
            // its own grain, so a claim left for the room's next hand-over was lost in a crash in
            // between and the box gave the prize again.
            var (count, lastClaimUnix) = (claim.Count, claim.LastClaimUnix);
            var hadCode = !claim.ReceivedCodes.Add(reward.Code);

            claim.Count++;
            claim.LastClaimUnix = now;
            claims[player.PlayerId] = claim;

            await WriteClaimsAsync(claims, ct);

            var result = await GrantAsync(player, reward, ct);

            Notify(player, result);

            if (
                result
                is WiredRewardResultType.RewardReceivedBadge
                    or WiredRewardResultType.RewardReceivedProduct
            )
            {
                given = true;

                continue;
            }

            // Nothing was given: the claim is taken back on the next hand-over.
            (claim.Count, claim.LastClaimUnix) = (count, lastClaimUnix);

            if (!hadCode)
                claim.ReceivedCodes.Remove(reward.Code);

            if (claim.Count == 0)
                claims.Remove(player.PlayerId);

            SaveClaims(claims);
        }

        return given;
    }

    private static bool IsIntervalOpen(
        WiredRewardClaim claim,
        WiredRewardIntervalType interval,
        int count,
        long now
    )
    {
        if (claim.Count == 0)
            return true;

        var window = interval switch
        {
            WiredRewardIntervalType.PerDays => (long)TimeSpan.FromDays(count).TotalSeconds,
            WiredRewardIntervalType.PerHours => (long)TimeSpan.FromHours(count).TotalSeconds,
            WiredRewardIntervalType.PerMinutes => (long)TimeSpan.FromMinutes(count).TotalSeconds,
            _ => long.MaxValue,
        };

        return window != long.MaxValue && now - claim.LastClaimUnix >= window;
    }

    private static WiredReward? PickReward(
        List<WiredReward> rewards,
        bool unique,
        WiredRewardClaim claim
    )
    {
        var candidates = unique
            ? rewards.Where(x => !claim.ReceivedCodes.Contains(x.Code)).ToList()
            : rewards;

        if (candidates.Count == 0)
            return null;

        if (unique)
            return candidates[Random.Shared.Next(candidates.Count)];

        var roll = Random.Shared.Next(1, 101);
        var cumulative = 0;

        foreach (var reward in candidates)
        {
            cumulative += reward.Probability;

            if (roll <= cumulative)
                return reward;
        }

        return null;
    }

    private async Task<WiredRewardResultType> GrantAsync(
        IRoomPlayer player,
        WiredReward reward,
        CancellationToken ct
    )
    {
        try
        {
            switch (reward.Type)
            {
                case WiredRewardType.Badge:
                    return await GrainFactory
                        .GetPlayerBadgeGrain(player.PlayerId)
                        .GiveBadgeAsync(reward.Code, ct)
                        ? WiredRewardResultType.RewardReceivedBadge
                        : WiredRewardResultType.RewardAlreadyReceived;
                case WiredRewardType.Product:
                {
                    var definition = DefinitionProvider.TryGetDefinitionByName(reward.Code);

                    if (definition is null)
                        return WiredRewardResultType.RewardNotFound;

                    var granted = await GrainFactory
                        .GetInventoryGrain(player.PlayerId)
                        .GrantFurnitureAsync(
                            definition.Id,
                            null,
                            // Wired moves are the server's: actor 0, the reward box as the ref.
                            MovementCause.New(
                                MovementCauses.WIRED_GIVE_REWARD,
                                0,
                                _ctx.RoomObject.ObjectId.Value
                            ),
                            ct
                        );

                    return granted is null
                        ? WiredRewardResultType.RewardNotFound
                        : WiredRewardResultType.RewardReceivedProduct;
                }
                default:
                    return WiredRewardResultType.RewardNotFound;
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Wired reward {Code} could not be granted to player {PlayerId} in room {RoomId}",
                reward.Code,
                player.PlayerId,
                _roomGrain.RoomId
            );

            return WiredRewardResultType.RewardNotFound;
        }
    }

    /// <summary>
    /// Told, not awaited: this runs in the room tick, and a message that fails must not keep the
    /// claim of a prize that was not given, nor the next users from theirs.
    /// </summary>
    private void Notify(IRoomPlayer player, WiredRewardResultType result) =>
        GrainFactory
            .SendComposerToPlayerAsync(
                player.PlayerId,
                new WiredRewardResultMessageComposer { Reason = result },
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "tell player {PlayerId} the result of a wired reward in room {RoomId}",
                player.PlayerId,
                _roomGrain.RoomId
            );

    private List<WiredReward> ParseRewards(string? stringParam)
    {
        var rewards = new List<WiredReward>();

        if (string.IsNullOrWhiteSpace(stringParam))
            return rewards;

        foreach (var entry in stringParam.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = entry.Split(',');

            if (parts.Length < 3)
                continue;

            if (
                !int.TryParse(
                    parts[0],
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var type
                )
                || !int.TryParse(
                    parts[2],
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var probability
                )
                || string.IsNullOrWhiteSpace(parts[1])
            )
                continue;

            rewards.Add(
                new WiredReward(
                    (WiredRewardType)type,
                    parts[1].Trim(),
                    Math.Clamp(probability, 0, 100)
                )
            );

            if (rewards.Count >= WiredConfig.MaxRewardsPerBox)
                break;
        }

        return rewards;
    }

    private Dictionary<int, WiredRewardClaim> LoadClaims() =>
        FurnitureExtraDataSections.Read<Dictionary<int, WiredRewardClaim>>(
            _ctx.RoomObject.ExtraData,
            WiredRewardClaim.SECTION,
            Logger
        ) ?? [];

    private void SaveClaims(Dictionary<int, WiredRewardClaim> claims) =>
        _ctx.RoomObject.ExtraData.UpdateSection(WiredRewardClaim.SECTION, claims);

    private async Task WriteClaimsAsync(
        Dictionary<int, WiredRewardClaim> claims,
        CancellationToken ct
    )
    {
        SaveClaims(claims);

        var persistence = GrainFactory.GetRoomPersistenceGrain(_roomGrain.RoomId);

        await persistence.EnqueueDirtyItemAsync(
            _roomGrain.RoomId,
            _ctx.RoomObject.GetSnapshot(),
            ct
        );
        await persistence.FlushNowAsync(ct);
    }
}
