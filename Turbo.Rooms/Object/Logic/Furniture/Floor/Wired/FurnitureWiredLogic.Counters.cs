using System.Collections.Generic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;

/// <summary>
/// What "Counter Reaches Set Time", "Adjust Counter Time" and "Counter Time Matches" share: their
/// first three params are a counter's time, as the client splits its two sliders: whole seconds,
/// minutes and the half second.
/// </summary>
public abstract partial class FurnitureWiredLogic
{
    private const int PARAM_COUNTER_SECONDS = 0;
    private const int PARAM_COUNTER_MINUTES = 1;
    private const int PARAM_COUNTER_HALF_SECOND = 2;

    /// <summary>
    /// Each part is pulled into its range, none refuses the save. On all three boxes seconds 60
    /// was stored as 59, minutes 100 and 500 as 99, a half second of 2 as 1, and -1 as 0 in each
    /// (official client capture 2026-12-24).
    /// </summary>
    protected static List<IWiredParamRule> CounterTimeRules =>
        [
            new WiredClampParamRule(0, 59, 0),
            new WiredClampParamRule(0, 99, 0),
            new WiredClampParamRule(0, 1, 0),
        ];

    /// <summary>The saved time in half seconds, what a counter counts in (<see cref="IWiredClock.HalfSeconds"/>).</summary>
    protected int GetCounterTime()
    {
        var seconds =
            GetIntParamOrDefault(PARAM_COUNTER_MINUTES, 0) * 60
            + GetIntParamOrDefault(PARAM_COUNTER_SECONDS, 0);

        return (seconds * 2) + GetIntParamOrDefault(PARAM_COUNTER_HALF_SECOND, 0);
    }
}
