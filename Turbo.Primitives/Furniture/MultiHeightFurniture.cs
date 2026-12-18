using System;
using System.Globalization;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Primitives.Furniture;

/// <summary>
/// Furni whose height changes with their state, by the step their furnidata gives as
/// <c>customparams</c>. The Builders Club building blocks (Large Block, Panel Block, Stick
/// Block...) go down, by a negative step of a quarter of their height (block -0.25 of 1, panel
/// -0.5 of 2.01, stick -1.00 of 4), so the last of their five states lies flat. The elevation
/// blocks, stages, stairs, pillars and slopes go up, by a positive one (<c>eleblock1</c> 0.5 from
/// 0, <c>hs_stage_blue</c> 0.64 from 0.8): the art of each is drawn one such step higher per state,
/// from the stack height at state 0. Most have the logic type <c>furniture_multiheight</c> in
/// their assets (the client's <c>FurnitureMultiHeightLogic</c>: a multi-state furni of variable
/// height), and the rest <c>furniture_multistate</c>.
/// </summary>
public static class MultiHeightFurniture
{
    public const string LOGIC_NAME = "furniture_multiheight";

    /// <summary>
    /// How much higher each state stands than the one before (lower, when negative): the first
    /// number of the custom params, or null when they give none. Only for a furni known to be one
    /// of these: a positive number is an avatar effect, a team or a trap's time on other furni.
    /// </summary>
    public static double? StepOf(FurnitureDefinitionSnapshot definition) =>
        StepOf(definition.TotalStates, definition.CustomParams);

    /// <summary>As the other, from a definition's state count and custom params.</summary>
    public static double? StepOf(int totalStates, string? customParams)
    {
        if (totalStates <= 1)
            return null;

        var text = customParams.AsSpan();
        var comma = text.IndexOf(',');

        return
            double.TryParse(
                comma < 0 ? text : text[..comma],
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var step
            )
            && double.IsFinite(step)
            && step != 0
            ? step
            : null;
    }

    /// <summary>
    /// Whether it is a building block that goes down, which its custom params alone say: nothing
    /// else has a negative number there. One that goes up is known by its classname.
    /// </summary>
    public static bool LowersByState(FurnitureDefinitionSnapshot definition) =>
        StepOf(definition) < 0;

    /// <summary>As the other, from a definition's state count and custom params.</summary>
    public static bool LowersByState(int totalStates, string? customParams) =>
        StepOf(totalStates, customParams) < 0;

    /// <summary>
    /// The height of one of these furni in a state: its stack height and a step per state, never
    /// below the floor. One whose definition gives no step goes down to flat in its last state.
    /// </summary>
    public static double HeightAt(FurnitureDefinitionSnapshot definition, int state)
    {
        double first = definition.StackHeight;
        var last = definition.TotalStates - 1;

        if (last < 1)
            return first;

        var step = StepOf(definition) ?? -first / last;

        return Math.Round(Math.Max(0, first + (Math.Clamp(state, 0, last) * step)), 2);
    }
}
