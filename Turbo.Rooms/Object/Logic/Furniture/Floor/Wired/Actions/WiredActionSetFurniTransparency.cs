using System.Collections.Generic;
using System.Collections.Immutable;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// WIRED Effect: Set Visibility (Flash <c>ActionTypeCodes.SET_FURNI_TRANSPARENCY</c> 61,
/// <c>actiontypes/_-z1S</c>, WIN63-202610201032): makes furni or users visible or invisible, and
/// optionally lets clicks pass through them. Who is told, and what is kept, is
/// <see cref="FurnitureWiredAppearanceActionLogic{TAppearance}"/>'s.
/// <para>
/// Int params, as the editor writes them (<c>readIntParamsFromForm</c>): the audience (selected
/// users / everyone), the transparency (0 visible, 100 invisible), allow click through, the
/// easing of the fade (0-4) and whether the target is users (merged section 0's type). A fresh
/// box opens with [0, 100, 0, 4, 0], picked furni and the triggering user twice; a
/// transparency other than 0 or 100 is refused with
/// <c>wiredfurni.error.set_furni_transparency.invalid_transparency</c> (official client capture
/// 2026-10-20).
/// </para>
/// </summary>
[RoomObjectLogic("wf_act_set_visibility")]
public class WiredActionSetFurniTransparency(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredAppearanceActionLogic<WiredTransparencySnapshot>(stuffDataFactory, ctx)
{
    private const int PARAM_TRANSPARENCY = 1;
    private const int PARAM_CLICK_THROUGH = 2;
    private const int PARAM_EASING = 3;
    private const int PARAM_TARGET_USERS = 4;

    public override int WiredCode => (int)WiredActionType.SET_FURNI_TRANSPARENCY;

    protected override int TargetUsersParam => PARAM_TARGET_USERS;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredBoolParamRule(false),
            new WiredEnumParamRule<WiredFurniTransparencyType>(WiredFurniTransparencyType.Invisible)
            {
                ErrorKey = WiredSaveErrors.SET_FURNI_TRANSPARENCY_INVALID_TRANSPARENCY,
            },
            new WiredBoolParamRule(false),
            // A fresh box opens with ease in-out (official client capture 2026-10-20, ints
            // [0, 100, 0, 4, 0]).
            new WiredEnumParamRule<WiredEasingModeType>(WiredEasingModeType.EaseInOut),
            new WiredBoolParamRule(false),
        ];

    protected override WiredTransparencySnapshot GetAppearance() =>
        new()
        {
            Transparency = (int)GetIntParamOrDefault(
                PARAM_TRANSPARENCY,
                WiredFurniTransparencyType.Invisible
            ),
            AllowClickThrough = GetIntParamOrDefault(PARAM_CLICK_THROUGH, false),
            EasingMode = GetIntParamOrDefault(PARAM_EASING, WiredEasingModeType.EaseInOut),
        };

    protected override IComposer ComposeForFurni(
        ImmutableArray<int> furniIds,
        WiredTransparencySnapshot appearance
    ) =>
        new WiredFurniTransparencyMessageComposer
        {
            FurniIds = furniIds,
            Transparency = appearance.Transparency,
            AllowClickThrough = appearance.AllowClickThrough,
            EasingMode = appearance.EasingMode,
        };

    protected override IComposer ComposeForUsers(
        ImmutableArray<int> roomIndices,
        WiredTransparencySnapshot appearance
    ) =>
        new WiredUserTransparencyMessageComposer
        {
            RoomIndices = roomIndices,
            Transparency = appearance.Transparency,
            AllowClickThrough = appearance.AllowClickThrough,
            EasingMode = appearance.EasingMode,
        };

    protected override void KeepForFurni(
        ImmutableArray<int> furniIds,
        WiredTransparencySnapshot appearance
    ) => WiredVisualizationSystem.KeepFurniTransparency(furniIds, appearance);

    protected override void KeepForUsers(
        ImmutableArray<int> roomIndices,
        WiredTransparencySnapshot appearance
    ) => WiredVisualizationSystem.KeepUserTransparency(roomIndices, appearance);
}
