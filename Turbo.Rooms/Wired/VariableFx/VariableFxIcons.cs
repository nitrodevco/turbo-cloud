using System.Collections.Frozen;

namespace Turbo.Rooms.Wired.VariableFx;

/// <summary>
/// The icons a number display may carry: the ids of the client editor's icon dropdown, its
/// campaign icons included. The client resolves an icon to an asset and throws when there is
/// none, so a name that is not on this list is never sent.
/// </summary>
internal static class VariableFxIcons
{
    private static readonly FrozenSet<string> ICONS = new[]
    {
        "battery",
        "burning",
        "cash",
        "cooldown",
        "droplet",
        "energy",
        "eye",
        "fish",
        "food",
        "freezing",
        "gems",
        "gold",
        "health",
        "honor",
        "magic",
        "mana",
        "poison",
        "repairing",
        "reputation",
        "shield",
        "stamina",
        "star_power",
        "stealth",
        "timeleft",
        "upgrading",
        "wooden_logs",
        "ranch.aubergine",
        "ranch.carrot",
        "ranch.corn",
        "ranch.egg",
        "ranch.grape",
        "ranch.potato",
        "ranch.pumpkin",
        "ranch.sapling",
        "ranch.tomato",
        "ranch.wheat",
        "xmas26.bauble_red",
        "xmas26.bauble_blue",
        "xmas26.bauble_green",
        "xmas26.bauble_gold",
        "xmas26.bell",
        "xmas26.candycane",
        "xmas26.coal",
        "xmas26.cookie",
        "xmas26.gingerbreadman",
        "xmas26.ice_cube",
        "xmas26.key",
        "xmas26.list",
        "xmas26.present_green",
        "xmas26.present_red",
        "xmas26.present_blue",
        "xmas26.present_purple",
        "xmas26.present_pink",
        "xmas26.present_orange",
        "xmas26.present_gold",
        "xmas26.santahat",
        "xmas26.snowball",
        "xmas26.stocking",
        "xmas26.ticket_red",
        "xmas26.ticket_blue",
        "xmas26.ticket_orange",
        "xmas26.ticket_green",
        "xmas26.tree",
    }.ToFrozenSet();

    public static bool IsKnown(string? icon) => icon is { Length: > 0 } && ICONS.Contains(icon);
}
