using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Cinematic Speech" (habbo-js 140 <c>UnknownDefaultActionType_83f113</c>): a card with a text
/// beside each speaker, for the affected users. Params: whether the speakers are users, the
/// timeout (on, ms), revealing the text gradually, "Next" (shown, after ms), what happens to the
/// viewer's variable when the card ends (operation, operand as number or variable, its target),
/// the side the speaker is drawn on, and which endings count. The first variable is the viewer's,
/// the second the operand's.
/// </summary>
[RoomObjectLogic("wf_act_cine_speech")]
public class WiredActionCinematicSpeech(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredCinematicActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_SPEAKERS_ARE_USERS = 0;
    private const int PARAM_HAS_TIMEOUT = 1;
    private const int PARAM_TIMEOUT = 2;
    private const int PARAM_REVEAL = 3;
    private const int PARAM_HAS_NEXT = 4;
    private const int PARAM_NEXT_AFTER = 5;
    private const int PARAM_OPERATION = 6;
    private const int PARAM_OPERAND_IS_VARIABLE = 7;
    private const int PARAM_OPERAND = 8;
    private const int PARAM_OPERAND_TARGET = 9;
    private const int PARAM_SPEAKER_ON_RIGHT = 10;
    private const int PARAM_COMPLETION = 11;

    private const int VARIABLE_VIEWER = 0;
    private const int VARIABLE_OPERAND = 1;

    private const int SLOT_REFERENCE_FURNI = 1;
    private const int SLOT_REFERENCE_USERS = 2;

    // A fresh box's, though the client's editor starts at 4000 (official client capture
    // 2026-12-21, like the operand of 1 and "Next" or a timeout counting).
    private const int MIN_TIMEOUT_MS = 1000;
    private const int DEFAULT_TIMEOUT_MS = 3000;
    private const int DEFAULT_OPERAND = 1;
    private const WiredSpeechCompletionFlags DEFAULT_COMPLETION =
        WiredSpeechCompletionFlags.Next | WiredSpeechCompletionFlags.Timeout;
    private const int DEFAULT_NEXT_AFTER_MS = 1000;
    private const int NO_NEXT = -1;

    public override int WiredCode => (int)WiredActionType.CINEMATIC_SPEECH;

    protected override bool AllowsWallFurni => true;

    public override int GetMaxVariableIds() => 2;

    protected override bool HasPositionalVariableIds => true;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredBoolParamRule(true),
            new WiredBoolParamRule(false),
            new WiredRangeParamRule(MIN_TIMEOUT_MS, MAX_DURATION_MS, DEFAULT_TIMEOUT_MS),
            new WiredBoolParamRule(true),
            new WiredBoolParamRule(true),
            new WiredRangeParamRule(0, MAX_DURATION_MS, DEFAULT_NEXT_AFTER_MS),
            new WiredEnumParamRule<WiredVariableOperationType>(WiredVariableOperationType.Add),
            new WiredBoolParamRule(false),
            WiredRules.AnyInt(DEFAULT_OPERAND),
            WiredRules.VariableTarget(WiredVariableTargetType.User),
            new WiredBoolParamRule(false),
            new WiredFlagsParamRule<WiredSpeechCompletionFlags>(DEFAULT_COMPLETION),
        ];

    protected override IReadOnlyList<WiredTextField> GetTextFields() => [ChatMessageField];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() =>
        [
            WiredSources.FurniOrSecondary,
            WiredSources.FurniOrSecondary.DefaultingTo(WiredFurniSourceType.TriggeredItem),
        ];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [WiredSources.Users, WiredSources.Users, WiredSources.Users];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        [.. AllVariablesContext(), .. TextPlaceholdersContext()];

    // The placeholders come from the other boxes of the stack, which change without this one.
    public override Task<bool> RefreshEditorContextAsync(CancellationToken ct) =>
        Task.FromResult(true);

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var text = ModerationModule.ApplyFilter(await ctx.FormatTextAsync(GetStringParam(), ct));

        if (string.IsNullOrWhiteSpace(text))
            return false;

        var viewers = GetViewers(ctx);
        var completion = GetCompletion(ctx);
        var shown = false;

        foreach (
            var speaker in GetSubjects(ctx, GetIntParamOrDefault(PARAM_SPEAKERS_ARE_USERS, true))
        )
        {
            var card = new WiredSpeechCard
            {
                Speaker = speaker,
                Text = text,
                TimeoutMs = GetIntParamOrDefault(PARAM_HAS_TIMEOUT, false)
                    ? GetIntParamOrDefault(PARAM_TIMEOUT, DEFAULT_TIMEOUT_MS)
                    : 0,
                NextAfterMs = GetIntParamOrDefault(PARAM_HAS_NEXT, true)
                    ? GetIntParamOrDefault(PARAM_NEXT_AFTER, DEFAULT_NEXT_AFTER_MS)
                    : NO_NEXT,
                RevealsText = GetIntParamOrDefault(PARAM_REVEAL, true),
                SpeakerOnRight = GetIntParamOrDefault(PARAM_SPEAKER_ON_RIGHT, false),
                Completion = completion,
            };

            foreach (var viewer in viewers)
                shown |= await CinematicSystem.ShowSpeechAsync(viewer, card, ct);
        }

        return shown;
    }

    /// <summary>
    /// What the card does to the viewer's variable, with the operand as it is now: the furni and
    /// users this run selected are gone by the time the card ends (inference).
    /// </summary>
    private WiredSpeechCompletion? GetCompletion(IWiredExecutionContext ctx)
    {
        var when = GetIntParamOrDefault(PARAM_COMPLETION, DEFAULT_COMPLETION);

        if (
            when == WiredSpeechCompletionFlags.None
            || GetVariable(VARIABLE_VIEWER)?.GetVarSnapshot() is not { } variable
            || variable.TargetType != WiredVariableTargetType.User
            || !variable.Flags.Has(WiredVariableFlags.CanWriteValue)
        )
            return null;

        long operand = GetIntParamOrDefault(PARAM_OPERAND, DEFAULT_OPERAND);

        if (
            GetIntParamOrDefault(PARAM_OPERAND_IS_VARIABLE, false)
            && !TryReadVariableOperand(
                VARIABLE_OPERAND,
                PARAM_OPERAND_TARGET,
                GetMergedSelection(ctx, SLOT_REFERENCE_FURNI, SLOT_REFERENCE_USERS),
                out operand
            )
        )
            return null;

        return new WiredSpeechCompletion(
            variable.VariableId,
            GetIntParamOrDefault(PARAM_OPERATION, WiredVariableOperationType.Add),
            operand,
            when
        );
    }
}
