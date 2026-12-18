using System;
using System.Globalization;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Primitives.Furniture;

/// <summary>
/// The fireworks (<c>fireworks_01</c> to <c>fireworks_15</c>, client logic
/// <c>furniture_fireworks</c>). The client draws state 0 as an empty firework with its charge
/// button, 1 as a charged one and 2 as its launch, whose animation fires the rockets (particle
/// emitter 2). Empty went with the pixels that charged one: a firework stands charged, and is
/// charged again once a launch has played.
/// </summary>
public static class FireworksFurniture
{
    public const string LOGIC_NAME = "fireworks";

    public const int EMPTY = 0;
    public const int CHARGED = 1;
    public const int LAUNCHING = 2;

    /// <summary>The launch of a firework whose custom params give none: most of Habbo's give 20 s.</summary>
    private static readonly TimeSpan _habboLaunch = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How long its launch lasts: the third of its custom params, in seconds. Habbo's furnidata
    /// gives each firework <c>fireworks_charge_&lt;n&gt;,10,&lt;seconds&gt;,10</c>, and that
    /// number rises and falls with the length of the rockets in the furni's own particle data
    /// (fireworks_01 7, fireworks_07 21). One whose custom params give none launches for 20 s.
    /// </summary>
    public static TimeSpan LaunchOf(FurnitureDefinitionSnapshot definition)
    {
        var fields = (definition.CustomParams ?? string.Empty).Split(',');

        return
            fields.Length > 2
            && int.TryParse(
                fields[2].Trim(),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var seconds
            )
            && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : _habboLaunch;
    }
}
