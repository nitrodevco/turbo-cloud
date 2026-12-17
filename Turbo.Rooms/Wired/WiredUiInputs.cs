using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Rooms.Wired;

/// <summary>
/// The names a wired window's inputs go by. The client sends the bare name (<c>primary</c>,
/// <c>key_up</c>); the "UI Input received" box, the environment and the room's events name the
/// window with it, <c>confirmation.primary</c> (habbo-js 140 <c>UnknownClass_ece851</c>
/// <c>inputPrefix</c>, <c>UnknownClass_7b52f2</c> for the keys).
/// </summary>
internal static class WiredUiInputs
{
    public const string PRIMARY = "primary";
    public const string SECONDARY = "secondary";
    public const string CLOSE = "close";

    private const int KEY_W = 87;
    private const int KEY_A = 65;
    private const int KEY_S = 83;
    private const int KEY_D = 68;

    /// <summary>
    /// The keys a keyboard offers, by code. T is kept for the chat bar
    /// (<c>wired.ui.keyboard.chat_shortcut</c>).
    /// </summary>
    private static readonly FrozenDictionary<int, string> KEY_NAMES = BuildKeyNames();

    /// <summary>The arrow each WASD key stands for while "Bind WASD keys to arrow keys" is on.</summary>
    private static readonly FrozenDictionary<int, int> WASD_ARROWS = new Dictionary<int, int>
    {
        [KEY_W] = 38,
        [KEY_A] = 37,
        [KEY_S] = 40,
        [KEY_D] = 39,
    }.ToFrozenDictionary();

    public static bool IsSupportedKey(int keyCode) => KEY_NAMES.ContainsKey(keyCode);

    /// <summary>The name of the choice at <paramref name="index"/>: its own id, or its place counted from 1.</summary>
    public static string OptionName(WiredUiOptionSnapshot option, int index) =>
        option.OptionId.Length > 0
            ? option.OptionId
            : (index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>Every input the window can send, by its bare name.</summary>
    public static IEnumerable<string> Of(WiredUiSnapshot ui)
    {
        switch (ui.Type)
        {
            case WiredUiType.Keyboard:
                var keys = ui.KeyCodes.AsEnumerable();

                // A bound key sends its arrow, whether the arrow itself is offered or not.
                if (ui.BindWasdToArrows)
                    keys = keys.Select(x => WASD_ARROWS.GetValueOrDefault(x, x)).Distinct();

                return keys.Where(IsSupportedKey).Select(x => KEY_NAMES[x]);
            case WiredUiType.Cutscene:
                return ui.Options.Select(OptionName);
            default:
                return ui.SecondaryLabel is null ? [PRIMARY, CLOSE] : [PRIMARY, SECONDARY, CLOSE];
        }
    }

    /// <summary>The same with the window's name before it.</summary>
    public static IEnumerable<string> PathsOf(WiredUiSnapshot ui) =>
        Of(ui).Select(x => PathOf(ui, x));

    public static string PathOf(WiredUiSnapshot ui, string input) => $"{PrefixOf(ui)}.{input}";

    private static string PrefixOf(WiredUiSnapshot ui) =>
        ui.Type switch
        {
            WiredUiType.Notification => "notification",
            WiredUiType.Warning => "warning",
            WiredUiType.Confirmation => "confirmation",
            WiredUiType.Keyboard => "keyboard",
            _ => $"cutscene.{ui.WindowId}",
        };

    private static FrozenDictionary<int, string> BuildKeyNames()
    {
        var names = new Dictionary<int, string>
        {
            [13] = "key_enter",
            [32] = "key_space",
            [37] = "key_left",
            [38] = "key_up",
            [39] = "key_right",
            [40] = "key_down",
        };

        for (var key = '0'; key <= '9'; key++)
            names[key] = $"key_{key}";

        for (var key = 'A'; key <= 'Z'; key++)
        {
            if (key != 'T')
                names[key] = $"key_{char.ToLowerInvariant(key)}";
        }

        return names.ToFrozenDictionary();
    }
}
