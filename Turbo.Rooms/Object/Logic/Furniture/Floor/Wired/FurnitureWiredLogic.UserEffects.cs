using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;

/// <summary>
/// What "Give User Effect" and "User Has Effect" share: their params are an effect id and
/// whether the effect is a picked furni's instead.
/// </summary>
public abstract partial class FurnitureWiredLogic
{
    private const int PARAM_USER_EFFECT = 0;
    private const int PARAM_USER_EFFECT_FROM_FURNI = 1;

    /// <summary>
    /// Any number but 0 reads the furni, and a param left out is 0: a save of the effect alone, or
    /// of nothing, was taken (official client capture 2026-12-23).
    /// </summary>
    protected static List<IWiredParamRule> UserEffectRules =>
        [
            WiredRules.NonNegative(WiredUserEffects.NONE),
            new WiredBoolParamRule(false) { NonZeroIsTrue = true },
        ];

    /// <summary>
    /// Refuses an effect the editor did not offer, and picks that are no effect furni. An effect
    /// the furni are to give is not looked at, nor are picks the box does not read (official client
    /// capture 2026-12-23).
    /// </summary>
    protected void RefuseUserEffect(UpdateWiredMessage update)
    {
        if (update.IntParams.ElementAtOrDefault(PARAM_USER_EFFECT_FROM_FURNI) == 0)
        {
            var effectId = update.IntParams.ElementAtOrDefault(PARAM_USER_EFFECT);

            if (!WiredUserEffects.Offered(WiredConfig).Contains(effectId))
                throw new WiredSaveRefusedException(WiredSaveErrors.USER_EFFECT_INVALID_EFFECT);

            return;
        }

        var readsPicks =
            update.FurniSources is not [{ Length: > 0 } sources, ..]
            || sources.Contains(WiredFurniSourceType.SelectedItems);

        if (
            readsPicks
            && (
                update.StuffIds.Count == 0
                || update.StuffIds.Any(id =>
                    !TryGetFloorItem(id, out var item) || WiredUserEffects.EffectOf(item) is null
                )
            )
        )
            throw new WiredSaveRefusedException(WiredSaveErrors.USER_EFFECT_REQUIRE_FX_FURNI);
    }

    /// <summary>The effect the box names, or those of the effect furni it reads.</summary>
    protected List<int> GetUserEffects(IWiredContext ctx) =>
        GetIntParamOrDefault(PARAM_USER_EFFECT_FROM_FURNI, false)
            ?
            [
                .. GetFloorItems(WiredSlotSelection.ForSlot(this, ctx, 0))
                    .Select(WiredUserEffects.EffectOf)
                    .OfType<int>(),
            ]
            : [GetIntParamOrDefault(PARAM_USER_EFFECT, WiredUserEffects.NONE)];
}
