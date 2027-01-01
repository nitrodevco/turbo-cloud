using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Configuration;

namespace Turbo.Rooms.Wired.Rules;

/// <summary>
/// The int param rules several boxes share. Every int a client saves into a box passes a rule
/// before it is stored, so a box should pick the narrowest rule that fits; <see cref="AnyInt"/>
/// is only for values that are genuinely unbounded.
/// </summary>
internal static class WiredRules
{
    /// <summary>What a variable hangs on. "None" is never a saved choice.</summary>
    public static IWiredParamRule VariableTarget(WiredVariableTargetType defaultTarget) =>
        new WiredEnumParamRule<WiredVariableTargetType>(
            defaultTarget,
            WiredVariableTargetType.Furni,
            WiredVariableTargetType.User,
            WiredVariableTargetType.Global,
            WiredVariableTargetType.Context
        );

    /// <summary>
    /// What Give and Remove Variable give a variable to or take it from, and what Has Variable
    /// asks. Their editors offer furni, user and context, adding the context source alone to
    /// furni and user (habbo-js <c>actiontypes/ObfDefaultActionType_92n.js</c>,
    /// <c>ObfDefaultActionType_A2y.js</c>, <c>conditions/ObfDefaultConditionType_X1P.js</c>
    /// <c>getCustomSourcesForMergedType</c>). Habbo's server takes a save that names a global
    /// variable all the same (seen on Habbo 2026-12-14, qlab-ctx14): the room always holds a
    /// global variable, so giving and removing it do nothing and asking for it is true
    /// (<see cref="IsAlwaysHeld"/>).
    /// </summary>
    public static IWiredParamRule HeldVariableTarget(WiredVariableTargetType defaultTarget) =>
        new WiredEnumParamRule<WiredVariableTargetType>(
            defaultTarget,
            WiredVariableTargetType.User,
            WiredVariableTargetType.Furni,
            WiredVariableTargetType.Context,
            WiredVariableTargetType.Global
        );

    /// <summary>
    /// Whether a target holds its variables from the start and for good: the room and its global
    /// variables. One read 0 before anything was done to it; Give Variable with 5, and with 9
    /// overriding, left it as it was; Remove Variable left it at 4; Has Variable was true of one
    /// nothing had touched (seen on Habbo 2026-12-14, qlab-ctx14 gl, qlab-ctx18 h1).
    /// </summary>
    public static bool IsAlwaysHeld(WiredVariableTargetType target) =>
        target == WiredVariableTargetType.Global;

    /// <summary>
    /// The three-way comparison radio (<c>wiredfurni.params.comparison.0</c> to <c>.2</c>): lower
    /// than, equals, higher than. The variable boxes offer all six and take the plain enum rule.
    /// <paramref name="defaultsOutOfRange"/> is for a box seen to store any other number as its
    /// default instead of refusing it.
    /// </summary>
    public static IWiredParamRule ThreeWayComparison(
        WiredComparisonType defaultComparison = WiredComparisonType.LessThan,
        bool defaultsOutOfRange = false
    ) =>
        new WiredEnumParamRule<WiredComparisonType>(
            defaultComparison,
            WiredComparisonType.LessThan,
            WiredComparisonType.Equals,
            WiredComparisonType.GreaterThan
        )
        {
            DefaultsOutOfRange = defaultsOutOfRange,
        };

    /// <summary>One of the four teams: a box that puts a user in a team or scores for one has no "any team".</summary>
    public static IWiredParamRule Team(GameTeamType defaultTeam = GameTeamType.Red) =>
        new WiredEnumParamRule<GameTeamType>(defaultTeam, [.. GameTeams.All]);

    /// <summary>
    /// The "User type" radio of Users By Type and Triggerer Matches: one kind, 1 Habbo, 2 pet or
    /// 4 bot, compared with <see cref="WiredUsers.TypeOf"/>. Habbo's server holds any number within
    /// 1 to 4, so 0 is stored as 1 and 5 as 4, and 3 names no kind (official client capture
    /// 2026-12-14, Users By Type, stack lab ctx3 u4b and ctx4 b; 2026-12-21, Triggerer Matches,
    /// qlab-ctx29 r1). Read it as an int and cast it: it is no mask.
    /// </summary>
    public static IWiredParamRule UserType() =>
        new WiredClampParamRule(
            (int)WiredUserTypeFlags.Player,
            (int)WiredUserTypeFlags.Bot,
            (int)WiredUserTypeFlags.Player
        );

    /// <summary>
    /// A hand item; one past the hotel's last is refused with "Hand item type is not allowed!"
    /// (<c>wiredfurni.error.invalid_handitem_type</c>). Inference: the editors offer a fixed list
    /// plus any captured hand item (<c>ensureOptionExists</c>, actiontypes/_-M2V.as:108,
    /// AS3 WIN63-202610131318), so the server's bound is the only one there is.
    /// </summary>
    public static IWiredParamRule HandItem(WiredConfig config) =>
        // A fresh hand item box (selector, condition, bot) holds item 2 on the official server
        // (2026-10-20T17-33-23 / 17-37-19 / 17-39-35-Open-wait).
        new WiredRangeParamRule(0, config.MaxHandItemId, 2)
        {
            ErrorKey = WiredSaveErrors.INVALID_HANDITEM_TYPE,
        };

    /// <summary>A tile coordinate or an offset between two tiles, either direction.</summary>
    public static IWiredParamRule TileOffset(WiredConfig config) =>
        new WiredRangeParamRule(-config.MaxCoordinate, config.MaxCoordinate, 0);

    /// <summary>Counts, unix seconds and other values that are never negative.</summary>
    public static IWiredParamRule NonNegative(int defaultValue = 0) =>
        new WiredRangeParamRule(0, int.MaxValue, defaultValue);

    /// <summary>
    /// No bound: one half of a 64-bit value, a bit mask, or a variable's value. Code reading it
    /// must cope with any int.
    /// </summary>
    public static IWiredParamRule AnyInt(int defaultValue = 0) => new WiredParamRule(defaultValue);
}
