using System;
using System.Globalization;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Primitives.Furniture;

/// <summary>
/// Furni that float on water: the beach boats, chairs, lilos and surfboards (<c>bw_*</c>) and the
/// gondolas, rafts, yachts, jetskis, swans and lilies of later lines. Their furnidata custom params
/// are <c>1,&lt;sink&gt;</c> (<c>bw_boat</c> <c>1,-0.3</c>, <c>bw_sboard</c> <c>1,-0.1</c>,
/// <c>js_jetski</c> <c>1,0</c>) and the client knows them only as multistate: state 1 draws them
/// afloat, with ripples round them, and the beach line's art lower by its sink (the boat 10 pixels
/// of the 32 a tile's height is drawn in, the surfboard 4). Morningstar's
/// <c>InteractionWaterItem</c> puts them in that state while every tile under them holds water.
/// </summary>
public static class FloatingFurniture
{
    public const string LOGIC_NAME = "floating";

    /// <summary>The state that draws it on dry ground.</summary>
    public const int AGROUND = 0;

    /// <summary>The state that draws it afloat, the first number of its custom params.</summary>
    public const int AFLOAT = 1;

    /// <summary>
    /// How much its height changes afloat: the second number of its custom params, 0 or below in
    /// every one of Habbo's; 0 when they give none.
    /// </summary>
    public static double SinkOf(FurnitureDefinitionSnapshot definition)
    {
        var customParams = definition.CustomParams.AsSpan();
        var comma = customParams.IndexOf(',');

        if (comma < 0)
            return 0;

        var rest = customParams[(comma + 1)..];
        var end = rest.IndexOf(',');

        return
            double.TryParse(
                end < 0 ? rest : rest[..end],
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var sink
            ) && double.IsFinite(sink)
            ? sink
            : 0;
    }

    /// <summary>Its height afloat: its stack height and its sink, never below the floor.</summary>
    public static double HeightAfloat(FurnitureDefinitionSnapshot definition) =>
        Math.Round(Math.Max(0, definition.StackHeight + SinkOf(definition)), 2);
}
