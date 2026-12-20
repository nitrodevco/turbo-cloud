using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;

/// <summary>
/// "Context Menu Item": a button of the room's own in the menu of users or of furni (habbo-js 140
/// <c>UnknownDefaultAddonType_4b76bd</c>). Who sees it: the restrictions (what kind of user or
/// furni it is for) and up to three visibility conditions, which all have to hold; up to three
/// more say whether it can be pressed. A press fires "User clicks context menu" for the item's
/// button id, wherever in the room that trigger stands.
/// <para>
/// Params: the type (1 users, 0 furni), three times a visibility and an enable condition of seven
/// ints (used, exists/absent/matches, target, comparison, value or variable, number, reference
/// target), then floor, wall, users, pets, bots, which users and which pets. Variable ids: the
/// subject and the reference of each condition in that order, as are the twelve input sources.
/// The text is the button id, a tab and what the button says.
/// </para>
/// </summary>
[RoomObjectLogic("wf_xtra_context_menu_item")]
public class WiredAddonContextMenuItem(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredAddonLogic(stuffDataFactory, ctx)
{
    private const int TYPE_FURNI = 0;
    private const int TYPE_USERS = 1;

    private const int CONDITION_COUNT = 6;
    private const int CONDITION_PARAMS = 7;

    // Within a condition's seven ints.
    private const int USED = 0;
    private const int MODE = 1;
    private const int TARGET = 2;
    private const int COMPARISON = 3;
    private const int WITH_VARIABLE = 4;
    private const int NUMBER = 5;
    private const int REFERENCE_TARGET = 6;

    private const int PARAM_FLOOR = 43;
    private const int PARAM_WALL = 44;
    private const int PARAM_USERS = 45;
    private const int PARAM_PETS = 46;
    private const int PARAM_BOTS = 47;
    private const int PARAM_WHICH_USERS = 48;
    private const int PARAM_WHICH_PETS = 49;
    private const int PARAM_COUNT = 50;

    private const int ID_MAX_LENGTH = 32;
    private const int TEXT_MAX_LENGTH = 100;

    private static readonly Regex IdPattern = new(
        @"\A[a-z0-9_]{1,32}\z",
        RegexOptions.CultureInvariant
    );

    public override int WiredCode => (int)WiredAddonType.CONTEXT_MENU_ITEM;

    public override int GetMaxVariableIds() => CONDITION_COUNT * 2;

    protected override bool HasPositionalVariableIds => true;

    protected override int GetMaxIntParams() => Math.Max(base.GetMaxIntParams(), PARAM_COUNT);

    protected override IReadOnlyList<WiredTextField> GetTextFields() =>
        [new WiredTextField(ID_MAX_LENGTH), new WiredTextField(TEXT_MAX_LENGTH)];

    public override List<IWiredParamRule> GetIntParamRules()
    {
        var rules = new List<IWiredParamRule>(PARAM_COUNT)
        {
            new WiredRangeParamRule(TYPE_FURNI, TYPE_USERS, TYPE_USERS),
        };

        for (var condition = 0; condition < CONDITION_COUNT; condition++)
            rules.AddRange([
                new WiredBoolParamRule(false),
                new WiredEnumParamRule<WiredPredicateModeType>(WiredPredicateModeType.Exists)
                {
                    ErrorKey = WiredSaveErrors.CONTEXT_MENU_INVALID_PREDICATE,
                },
                PredicateTarget(WiredVariableTargetType.User),
                new WiredEnumParamRule<WiredComparisonType>(WiredComparisonType.Equals)
                {
                    ErrorKey = WiredSaveErrors.CONTEXT_MENU_INVALID_PREDICATE,
                },
                new WiredBoolParamRule(false),
                WiredRules.AnyInt(),
                PredicateTarget(WiredVariableTargetType.Global),
            ]);

        // A fresh box is in the menu of every kind (official client capture 2026-12-19).
        rules.AddRange([
            new WiredBoolParamRule(true),
            new WiredBoolParamRule(true),
            new WiredBoolParamRule(true),
            new WiredBoolParamRule(true),
            new WiredBoolParamRule(true),
            new WiredEnumParamRule<WiredMenuUserType>(WiredMenuUserType.Everyone)
            {
                ErrorKey = WiredSaveErrors.CONTEXT_MENU_INVALID_RESTRICTIONS,
            },
            new WiredEnumParamRule<WiredMenuPetType>(WiredMenuPetType.All)
            {
                ErrorKey = WiredSaveErrors.CONTEXT_MENU_INVALID_RESTRICTIONS,
            },
        ]);

        return rules;
    }

    private static WiredEnumParamRule<WiredVariableTargetType> PredicateTarget(
        WiredVariableTargetType defaultTarget
    ) =>
        new(
            defaultTarget,
            WiredVariableTargetType.Global,
            WiredVariableTargetType.Furni,
            WiredVariableTargetType.User
        )
        {
            ErrorKey = WiredSaveErrors.CONTEXT_MENU_INVALID_PREDICATE,
        };

    // A menu opens outside a running stack, so there is no selector, signal or pick to read: a
    // condition is about the user who opens the menu, or the user or furni it is opened on.
    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() =>
        [
            .. Enumerable.Repeat<WiredFurniSourceType[]>(
                [WiredFurniSourceType.TriggeredItem],
                CONDITION_COUNT * 2
            ),
        ];

    // Habbo sends the clicked user twice in every slot (official client capture 2026-12-19); the
    // client's editor makes its own list of the two out of it.
    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [
            .. Enumerable.Repeat<WiredPlayerSourceType[]>(
                [
                    WiredPlayerSourceType.TriggeredUser,
                    WiredPlayerSourceType.ClickedUser,
                    WiredPlayerSourceType.ClickedUser,
                ],
                CONDITION_COUNT * 2
            ),
        ];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        [.. AllVariablesContext(), .. TextPlaceholdersContext()];

    // It does its work while its stack rests.
    public override bool FlashesWithStack => false;

    public bool IsForUsers => GetIntParamOrDefault(0, TYPE_USERS) == TYPE_USERS;

    /// <summary>The button id its trigger names it by; empty while the box is not configured.</summary>
    public string ButtonId => Split().Id;

    /// <summary>What the button says, its placeholders as they were written.</summary>
    public string ButtonText => Split().Text;

    private (string Id, string Text) Split()
    {
        var parts = (_wiredData?.StringParam ?? string.Empty).Split(WiredTextField.SEPARATOR, 2);

        return (parts[0], parts.Length > 1 ? parts[1] : string.Empty);
    }

    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        var parts = (update.StringParam ?? string.Empty).Split(WiredTextField.SEPARATOR);
        var id = parts[0].ToLowerInvariant();
        var text = parts.Length > 1 ? parts[1] : string.Empty;

        // Both empty is a box somebody has yet to set up, which the editor lets pass.
        if (id.Length > 0 && !IdPattern.IsMatch(id))
            throw new WiredSaveRefusedException(WiredSaveErrors.CONTEXT_MENU_INVALID_ID);

        if (
            parts.Length > 2
            || text.Length > TEXT_MAX_LENGTH
            || text.Any(char.IsControl)
            || (id.Length > 0 && string.IsNullOrWhiteSpace(text))
        )
            throw new WiredSaveRefusedException(WiredSaveErrors.CONTEXT_MENU_INVALID_TEXT);

        if (
            id.Length > 0
            && FurniModule
                .LogicsOfAll<WiredAddonContextMenuItem>()
                .Any(x => x != this && x.ButtonId == id)
        )
            throw new WiredSaveRefusedException(WiredSaveErrors.CONTEXT_MENU_DUPLICATE_ID);

        RefuseInvalidPredicates(update);

        return base.ApplyWiredUpdateAsync(
            ctx,
            update with
            {
                StringParam = $"{id}{WiredTextField.SEPARATOR}{text}",
            },
            ct
        );
    }

    private void RefuseInvalidPredicates(UpdateWiredMessage update)
    {
        // A wrong number of ints is the base's to refuse.
        if (update.IntParams.Count != PARAM_COUNT)
            return;

        var forUsers = update.IntParams[0] == TYPE_USERS;

        for (var condition = 0; condition < CONDITION_COUNT; condition++)
        {
            var first = 1 + condition * CONDITION_PARAMS;

            if (update.IntParams[first + USED] == 0)
                continue;

            var matches = update.IntParams[first + MODE] == (int)WiredPredicateModeType.Matches;

            if (
                !IsUsable(
                    update.VariableIds.ElementAtOrDefault(condition * 2),
                    update.IntParams[first + TARGET],
                    matches,
                    forUsers
                )
                || (
                    matches
                    && update.IntParams[first + WITH_VARIABLE] != 0
                    && !IsUsable(
                        update.VariableIds.ElementAtOrDefault(condition * 2 + 1),
                        update.IntParams[first + REFERENCE_TARGET],
                        needsValue: true,
                        forUsers
                    )
                )
            )
                throw new WiredSaveRefusedException(WiredSaveErrors.CONTEXT_MENU_INVALID_PREDICATE);
        }
    }

    private bool IsUsable(string? variableId, int target, bool needsValue, bool forUsers)
    {
        if (
            !WiredVariableId.TryParse(variableId ?? string.Empty, out var id)
            || WiredSystem.GetVariableById(id) is not { } variable
        )
            return false;

        var snapshot = variable.GetVarSnapshot();

        // A user's menu has no furni to ask about.
        return (int)snapshot.TargetType == target
            && !(forUsers && snapshot.TargetType == WiredVariableTargetType.Furni)
            && !snapshot.Flags.Has(WiredVariableFlags.RequiresExecutionContext)
            && (!needsValue || snapshot.Flags.Has(WiredVariableFlags.HasValue));
    }

    /// <summary>Whether the item is in the menu the viewer opened on an avatar, its conditions aside.</summary>
    public bool IsFor(IRoomPlayer viewer, IRoomAvatar clicked)
    {
        if (!IsForUsers || ButtonId.Length == 0)
            return false;

        switch (clicked)
        {
            case IRoomPet pet:
                return GetIntParamOrDefault(PARAM_PETS, true)
                    && GetIntParamOrDefault(PARAM_WHICH_PETS, WiredMenuPetType.All) switch
                    {
                        WiredMenuPetType.Mine => pet.OwnerId == viewer.PlayerId,
                        WiredMenuPetType.NotMine => pet.OwnerId != viewer.PlayerId,
                        _ => true,
                    };
            case IRoomBot:
                return GetIntParamOrDefault(PARAM_BOTS, true);
        }

        if (!GetIntParamOrDefault(PARAM_USERS, true))
            return false;

        var isMe = clicked.ObjectId == viewer.ObjectId;
        var mine = GameSystem.GetTeam(viewer.ObjectId);
        var theirs = GameSystem.GetTeam(clicked.ObjectId);

        return GetIntParamOrDefault(PARAM_WHICH_USERS, WiredMenuUserType.Everyone) switch
        {
            // Someone on no team has no team mates; somebody without a team is in no "other team".
            WiredMenuUserType.SameTeam => mine != GameTeamType.None && mine == theirs,
            WiredMenuUserType.OtherTeams => theirs != GameTeamType.None && mine != theirs,
            WiredMenuUserType.EveryoneButMe => !isMe,
            WiredMenuUserType.OnlyMe => isMe,
            _ => true,
        };
    }

    /// <summary>Whether the item is in this furni's menu, its conditions aside.</summary>
    public bool IsFor(IRoomItem furni) =>
        !IsForUsers
        && ButtonId.Length > 0
        && GetIntParamOrDefault(furni is IRoomWallItem ? PARAM_WALL : PARAM_FLOOR, true);

    public bool IsVisible(IWiredContext ctx) => Holds(ctx, 0) && Holds(ctx, 2) && Holds(ctx, 4);

    public bool IsEnabled(IWiredContext ctx) => Holds(ctx, 1) && Holds(ctx, 3) && Holds(ctx, 5);

    private bool Holds(IWiredContext ctx, int condition)
    {
        var first = 1 + condition * CONDITION_PARAMS;

        if (!GetIntParamOrDefault(first + USED, false))
            return true;

        // Its variable left the room: the condition cannot hold.
        if (GetVariable(condition * 2) is not { } variable)
            return false;

        var target = GetTargetType(variable, first + TARGET);
        var values = GetTargetIds(target, GetMergedSelection(ctx, condition * 2))
            .Select(id => ReadVariable(variable, target, id))
            .OfType<WiredVariableValue>()
            .ToList();

        switch (GetIntParamOrDefault(first + MODE, WiredPredicateModeType.Exists))
        {
            case WiredPredicateModeType.Exists:
                return values.Count > 0;
            case WiredPredicateModeType.Absent:
                return values.Count == 0;
        }

        long reference = GetIntParamOrDefault(first + NUMBER, 0);

        if (
            GetIntParamOrDefault(first + WITH_VARIABLE, false)
            && !TryReadVariableOperand(
                condition * 2 + 1,
                first + REFERENCE_TARGET,
                GetMergedSelection(ctx, condition * 2 + 1),
                out reference
            )
        )
            return false;

        var comparison = GetIntParamOrDefault(first + COMPARISON, WiredComparisonType.Equals);

        return values.Any(x => WiredComparison.Compare(comparison, x, reference));
    }
}
