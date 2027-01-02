using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Copies;

/// <summary>
/// Where a room copy names clothing, an effect or a pet, which each hotel numbers for itself
/// (<see cref="ContentNumbers"/>): the outfits of its bots, mannequins, football gates and the
/// wired boxes that dress a bot, the effect a wired box gives or asks for, and the type of its
/// pets. The same places are written over as a room is exported and as one is built.
/// </summary>
internal static class RoomCopyNumbers
{
    private const string BOT_CLOTHES = "wf_act_bot_clothes";

    /// <summary>The effect of no effect, which is what a box is left with when its own is not here.</summary>
    private const int NO_EFFECT = 0;

    /// <summary>The boxes whose first number is an effect.</summary>
    internal static readonly FrozenSet<string> EFFECT_BOXES = new[]
    {
        "wf_act_give_effect",
        "wf_act_give_user_effect",
        "wf_act_give_user_effect_sandbox",
        "wf_cnd_wearing_effect",
        "wf_cnd_not_wearing_fx",
        "wf_cnd_user_has_effect",
        "wf_cnd_not_user_has_effect",
    }.ToFrozenSet(StringComparer.Ordinal);

    public static RoomCopy Write(
        RoomCopy copy,
        ContentTranslation numbers,
        IFurnitureDefinitionProvider definitions
    ) =>
        copy with
        {
            FloorItems =
            [
                .. copy.FloorItems.Select(x =>
                    Write(
                        x,
                        definitions.DefinitionOf(x.Name, ProductType.Floor, x.Sprite)?.LogicName
                            ?? x.Name,
                        numbers
                    )
                ),
            ],
            Bots =
            [
                .. copy.Bots.Select(x =>
                    x.Figure is { } figure ? x with { Figure = numbers.Figure(figure) } : x
                ),
            ],
            Pets =
            [
                .. copy.Pets.Select(x =>
                    x.Figure is { } figure
                        ? x with
                        {
                            Figure = numbers.FirstField(ContentNumberKind.Pet, figure),
                        }
                        : x
                ),
            ],
        };

    private static RoomCopyFloorItem Write(
        RoomCopyFloorItem item,
        string? logic,
        ContentTranslation numbers
    )
    {
        if (item.Data is { } data)
            item = item with { Data = Write(data, logic, numbers) };

        if (item.Wired is not { } wired)
            return item;

        if (logic == BOT_CLOTHES && wired.Text is { } text)
        {
            var figure = text.IndexOf(WiredTextField.SEPARATOR) + 1;

            return figure == 0
                ? item
                : item with
                {
                    Wired = wired with { Text = text[..figure] + numbers.Figure(text[figure..]) },
                };
        }

        return logic is not null && EFFECT_BOXES.Contains(logic)
            ? item with
            {
                Wired = WithEffect(wired, numbers),
            }
            : item;
    }

    private static RoomCopyStuffData Write(
        RoomCopyStuffData data,
        string? logic,
        ContentTranslation numbers
    )
    {
        if (
            data.Kind == RoomCopyStuffKind.Map
            && data.Map.TryGetValue(MannequinData.FIGURE, out var outfit)
            && outfit is not null
        )
            return data with
            {
                Map = new Dictionary<string, string?>(data.Map)
                {
                    [MannequinData.FIGURE] = numbers.Figure(outfit),
                },
            };

        if (
            logic != FurnitureClothingChangeLogic.LOGIC_NAME
            || data.Kind != RoomCopyStuffKind.Legacy
            || string.IsNullOrEmpty(data.Value)
        )
            return data;

        var (boy, girl) = ClothingChangeData.Parse(data.Value);

        return data with
        {
            Value = ClothingChangeData.Compose(numbers.Figure(boy), numbers.Figure(girl)),
        };
    }

    /// <summary>
    /// The box with its effect written over. A number has no room for a name, so one of the
    /// hotel's own is in <see cref="RoomCopyWired.Effect"/> with no effect for the number.
    /// </summary>
    private static RoomCopyWired WithEffect(RoomCopyWired wired, ContentTranslation numbers)
    {
        if (wired.Effect is null && wired.Ints.Count == 0)
            return wired;

        var written = numbers.Token(
            ContentNumberKind.Effect,
            wired.Effect ?? wired.Ints[0].ToString(CultureInfo.InvariantCulture)
        );
        var numbered = int.TryParse(
            written,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var effect
        );

        return wired with
        {
            Ints = [numbered ? effect : NO_EFFECT, .. wired.Ints.Skip(1)],
            Effect = numbered ? null : written,
        };
    }
}
