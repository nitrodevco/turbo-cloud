using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Set Speech Visibility" (habbo-js 140 <c>UnknownDefaultActionType_46702a</c>): who can see the
/// line that set off the "User Says Keyword" of its stack, and the colour of the mark their
/// client puts on it. The line goes out before the stack's effects run, so the chat asks the
/// stack first (<see cref="Grains.Systems.RoomWiredSystem.GetSpeechVisibilityAsync"/>) and the
/// effect does nothing of its own when it runs. That is why it takes no delay.
/// </summary>
[RoomObjectLogic("wf_act_set_speech_visibility")]
public class WiredActionSetSpeechVisibility(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_COLOR = 0;

    // The palette of the editor's colour picker (habbo-js 140 UnknownClass_1795c4).
    private const int MAX_COLOR = 8;

    public override int WiredCode => (int)WiredActionType.SET_SPEECH_VISIBILITY;

    public int Color => GetIntParamOrDefault(PARAM_COLOR, 0);

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredRangeParamRule(0, MAX_COLOR, 0)];

    // A save without the colour was taken (official client capture 2026-12-23).
    protected override int GetRequiredIntParamCount() => 0;

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        [
            new WiredSpeechVisibilityContextSnapshot
            {
                ContextType = WiredContextType.SpeechVisibility,
                IsInForce = FurniModule
                    .GetFloorItemsOnTile(_ctx.GetTileIdx())
                    .Any(x => x.Logic is WiredTriggerHabboSaysKeyword),
            },
        ];

    // Whether a trigger stands here changes without this box.
    public override Task<bool> RefreshEditorContextAsync(CancellationToken ct) =>
        Task.FromResult(true);

    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        if (update.IntParams is [< 0 or > MAX_COLOR, ..])
            throw new WiredSaveRefusedException(WiredSaveErrors.SPEECH_VISIBILITY_INVALID_COLOR);

        // A delay of 4 was refused (official client capture 2026-12-23).
        if (update.DefinitionSpecifics is [int and not 0, ..])
            throw new WiredSaveRefusedException(WiredSaveErrors.INVALID_DELAY);

        return base.ApplyWiredUpdateAsync(ctx, update, ct);
    }

    /// <summary>Who may see the line, for a run of the stack that is only asked about.</summary>
    internal IEnumerable<IRoomPlayer> GetAudience(IWiredContext ctx) =>
        GetPlayers(WiredSlotSelection.ForUserSlot(this, ctx, 0));
}
