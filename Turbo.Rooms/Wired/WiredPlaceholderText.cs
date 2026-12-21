using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;

namespace Turbo.Rooms.Wired;

/// <summary>Parsing of the "name" or "name\tdelimiter" string param of the placeholder addons.</summary>
public static class WiredPlaceholderText
{
    /// <summary>
    /// How a player writes a placeholder in a wired text: its sigil and its name in brackets,
    /// "$(name)" for the text output add-ons and "#(name)" for the capturer
    /// (<c>PlaceholderNameSection</c>: "Use this by typing $(name) in Wired texts").
    /// </summary>
    public static string Token(char sigil, string name) => $"{sigil}({name})";

    /// <summary>The name inside a token: <c>name</c> for <c>$(name)</c>; empty for an empty token.</summary>
    public static string NameOf(string token) => token.Length > 3 ? token[2..^1] : string.Empty;

    /// <summary>
    /// The placeholder "WIRED Trigger: User Says Keyword" creates for its stack, filled with what
    /// was said (Wired Faculty announcement, 12/10/2026: "Placeholder $(trigger_text)
    /// automatically created for WIRED Trigger: User Says Keyword").
    /// </summary>
    public const string TRIGGER_TEXT_NAME = "trigger_text";

    /// <summary><c>$(trigger_text)</c>, as a text writes it.</summary>
    public static readonly string TriggerTextToken = Token('$', TRIGGER_TEXT_NAME);

    /// <summary>
    /// What Habbo writes where a text has no value: "null". Send Link Message "from the trigger"
    /// sends it after a trigger that carried no text (recorded: a walk-on trigger); a Variable
    /// placeholder prints it for a holder without a value; a Send Link Dataframe row sends it as
    /// the text of a variable nobody holds; a received dataframe fills a placeholder with it for a
    /// key the dataframe does not carry (official client capture 2026-12-21, stack lab ctx25 and
    /// ctx26).
    /// </summary>
    public const string NO_VALUE_TEXT = "null";

    private const string DEFAULT_DELIMITER = ", ";

    /// <summary>
    /// A text placeholder's save (Username, Furni Name, Variable placeholder) as it is stored:
    /// refused as Habbo refuses its name or delimiter (<see cref="WiredNameRules.PlaceholderError"/>)
    /// or a name another placeholder on the stack has (<see cref="IsNameTakenOnStack"/>); else the
    /// name in lower case, and the delimiter only with "show all". Habbo opened a Username
    /// placeholder saved "ABC" as "abc", and one saved "u", a tab and "x" without "show all" as
    /// "u" (official client capture 2026-12-21, qlab-ctx29 a1; the other two are its siblings).
    /// </summary>
    public static UpdateWiredMessage CheckSave(
        IWiredTextPlaceholder box,
        IEnumerable<IRoomFloorItem> stack,
        UpdateWiredMessage update
    )
    {
        var showsAll = update.IntParams is [1, ..];

        if (WiredNameRules.PlaceholderError(update.StringParam, showsAll) is { } error)
            throw new WiredSaveRefusedException(error);

        var text = update.StringParam ?? string.Empty;
        var tab = text.IndexOf('\t');
        var name = (tab < 0 ? text : text[..tab]).ToLowerInvariant();
        var stored = showsAll && tab >= 0 ? name + text[tab..] : name;

        if (IsNameTakenOnStack(box, stack, stored))
            throw new WiredSaveRefusedException(WiredSaveErrors.CAPTURE_DESTINATION_CONFLICT);

        return update with
        {
            StringParam = stored,
        };
    }

    /// <summary>
    /// Whether another placeholder on <paramref name="box"/>'s stack, of any kind, has the name
    /// <paramref name="stringParam"/> gives: Habbo refuses that save with
    /// <c>wiredfurni.error.link.destination_conflict</c> (official client capture 2026-10-24, W3 lab
    /// addon.14.R2 / addon.15.R2 / addon.19.R2, 3/3; a Username "x" and a Furni Name "x" in one
    /// stack, the second save refused in both orders, 2026-10-25T01-11, addon.14.X7, 2/2).
    /// </summary>
    public static bool IsNameTakenOnStack(
        IWiredTextPlaceholder box,
        IEnumerable<IRoomFloorItem> stack,
        string? stringParam
    )
    {
        var (name, _) = SplitNameAndDelimiter(stringParam);

        if (name.Length == 0)
            return false;

        var token = Token('$', name);

        return stack.Any(item =>
            item.Logic is IWiredTextPlaceholder other
            && !ReferenceEquals(other, box)
            && other.Token == token
        );
    }

    /// <summary>
    /// The placeholders that fill a text: of two with one name, which can share a stack when moved
    /// there by hand, the one with the higher item id, whatever their order on the stack or which
    /// was saved last (official client capture 2026-10-24, W3 lab addon.14/15/19.X5, 4/4).
    /// </summary>
    public static IEnumerable<IWiredTextPlaceholder> HighestIdPerName(
        IReadOnlyList<IWiredTextPlaceholder> placeholders
    ) =>
        placeholders.Where(placeholder =>
            !placeholders.Any(other =>
                !ReferenceEquals(other, placeholder)
                && other.Token.Length > 0
                && other.Token == placeholder.Token
                && ItemId(other) > ItemId(placeholder)
            )
        );

    private static int ItemId(IWiredTextPlaceholder placeholder) =>
        placeholder is FurnitureWiredLogic box ? box.ObjectId.Value : 0;

    public static (string name, string delimiter) SplitNameAndDelimiter(string? stringParam)
    {
        if (string.IsNullOrWhiteSpace(stringParam))
            return (string.Empty, DEFAULT_DELIMITER);

        var index = stringParam.IndexOf('\t');

        if (index < 0)
            return (stringParam.Trim(), DEFAULT_DELIMITER);

        var delimiter = stringParam[(index + 1)..];

        return (stringParam[..index].Trim(), delimiter.Length == 0 ? DEFAULT_DELIMITER : delimiter);
    }
}
