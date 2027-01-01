using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.WiredTrading;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.WiredTrading;

/// <summary>
/// A wired contract: what a player pays, trades or is rewarded when an Initiate Transaction box
/// offers it. The contract is the furni's extra data (<see cref="WiredContractData"/>); anyone
/// who may read the room's wired opens it, and whoever may modify the room's wired saves it,
/// within the limits the client's editor draws (<see cref="Configuration.WiredChestConfig"/>).
/// </summary>
public abstract class FurnitureWiredContractLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public abstract WiredContractType ContractType { get; }

    /// <summary>The contract as saved, or the empty one of its type the editor starts from.</summary>
    public WiredContractSnapshot Contract =>
        (
            FurnitureExtraDataSections
                .Read<WiredContractData>(
                    _ctx.RoomObject.ExtraData,
                    WiredContractData.SECTION,
                    Logger
                )
                ?.Contract
            ?? Empty()
        ) with
        {
            ContractId = _ctx.ObjectId,
            Type = ContractType,
        };

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (!(await GetPermissionsAsync(ctx)).CanRead)
            return;

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new WiredOpenContractMessageComposer { ContractId = _ctx.ObjectId },
            ct
        );
    }

    public override async Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        switch (interaction)
        {
            case OpenContractInteraction:
                if (!(await GetPermissionsAsync(ctx)).CanRead)
                    return Reject(ctx, interaction, "may not read wired");

                await GrainFactory.SendComposerToPlayerAsync(
                    ctx.PlayerId,
                    new WiredContractContentsMessageComposer { Contract = Contract },
                    ct
                );

                return true;
            case UpdateContractInteraction update:
                if (!(await GetPermissionsAsync(ctx)).CanModify)
                    return Reject(ctx, interaction, "may not modify wired");

                var saved = WiredContractRules.Normalize(
                    update.Contract,
                    _ctx.ObjectId,
                    ContractType,
                    WiredChestConfig,
                    DefinitionProvider
                );
                // Habbo refuses a reward's category its editor does not offer, and saves a payment's
                // (official client capture 2026-12-25, qlab-ctx68).
                var failCode =
                    saved is null ? WiredContractFailCodes.INVALID_RULES
                    : ContractType == WiredContractType.Reward
                    && !Enum.IsDefined((WiredEarningsCategory)update.Contract.RewardCategory)
                        ? WiredContractFailCodes.INVALID_EARNING_CATEGORY
                    : null;

                if (saved is not null && failCode is null)
                    _ctx.RoomObject.ExtraData.UpdateSection(
                        WiredContractData.SECTION,
                        new WiredContractData { Contract = saved }
                    );

                await GrainFactory.SendComposerToPlayerAsync(
                    ctx.PlayerId,
                    new WiredContractUpdateResultMessageComposer
                    {
                        ContractId = _ctx.ObjectId,
                        IsSuccess = failCode is null,
                        FailCode = failCode ?? string.Empty,
                    },
                    ct
                );

                return failCode is null;
            default:
                return false;
        }
    }

    private async Task<(bool CanModify, bool CanRead)> GetPermissionsAsync(ActionContext ctx) =>
        WiredSystem.GetPermissions(await SecurityModule.GetControllerLevelAsync(ctx));

    /// <summary>The empty contract of this type; the client draws nothing for a missing side.</summary>
    private WiredContractSnapshot Empty() =>
        new()
        {
            ContractId = _ctx.ObjectId,
            Type = ContractType,
            Definition = new()
            {
                YouGive = ContractType == WiredContractType.Reward ? null : [],
                YouGet = ContractType == WiredContractType.Payment ? null : new() { Nodes = [] },
            },
            LayoutType = WiredContractRules.GENERIC_LAYOUT,
            RewardCategory = (int)WiredEarningsCategory.Games,
            // Habbo's editor opens a new reward contract with "Show pop-up by default" ticked.
            ShowDialog = ContractType == WiredContractType.Reward,
        };
}
