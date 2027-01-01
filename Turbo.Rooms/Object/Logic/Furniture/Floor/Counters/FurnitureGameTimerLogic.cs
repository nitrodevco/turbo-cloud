using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Counters;

/// <summary>
/// The game timers (the Battle Banzai, Football and Freeze counters: bb_counter, fball_counter,
/// es_counter, and the standless fball_c26_standlesscounter): they count a game down, in half
/// seconds on the room's beat, and show the seconds left. The game ends half a second after the
/// counter shows 0. The official client shows a Banzai counter with <c>~clock.is_game_aware</c>
/// and <c>~clock.pulse_count</c> as the time left in pulses.
/// The counter that started the game last owns it (<c>docs/room-games.md</c>, checked on Habbo by
/// hand 2026-12-11). A counter that does not own the game holds, runs out and stops for itself
/// alone, and starting it takes the game over.
/// <para>
/// By hand its reset ("2", the counter's reset sprite) picks the game's time: each one the next of
/// the times its definition's custom params list, in seconds, and round again (Habbo's furnidata
/// gives <c>bb_counter</c>, <c>es_counter</c> and <c>fball_counter</c> "30,60,120,180,300,600";
/// a definition that lists none has the one time <c>GameDefaultDurationSeconds</c>); once a
/// game ran down, the first reset shows the chosen time again without moving on, and a start from
/// 0 starts it (official client capture 2026-10-26, session 012541 t 250.3-263.1, 315-318,
/// 1806.3-1821.0: 13/13 moves on, 1/1 back to the chosen time; start from 0, t 1444.7). So does
/// a reset of one that is held or stopped (2026-12-24, qlab-ctx36 e1, e3 and e7).
/// </para>
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureGameTimerLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureClockLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "game_timer";

    /// <summary>The times a reset goes through, in seconds, shortest first; read once.</summary>
    private int[]? _durations;

    /// <summary>The time a reset last chose; before any, what the counter showed when it was loaded.</summary>
    private int _chosenSeconds;

    public override bool IsGameAware => true;

    protected override int HalfSecondsPerBeat => -1;

    protected override int RestHalfSeconds => ChosenSeconds() * 2;

    protected override bool HasTimeLeft => HalfSeconds > 0;

    private int Seconds => HalfSeconds / 2;

    public override Task OnAttachAsync(CancellationToken ct)
    {
        _chosenSeconds = Math.Max(0, GetState());
        HalfSeconds = _chosenSeconds * 2;

        return base.OnAttachAsync(ct);
    }

    protected override Task ResetByHandAsync(CancellationToken ct)
    {
        _chosenSeconds = NextChoice();

        return ResetAsync(ct);
    }

    protected override Task OnRanOutAsync(CancellationToken ct) => StopAsync(ct);

    private int ChosenSeconds() =>
        _chosenSeconds > 0 ? _chosenSeconds : RoomConfig.GameDefaultDurationSeconds;

    /// <summary>
    /// What a reset by hand shows: at rest the next of its times, and the chosen one again for a
    /// counter held, stopped or set to another time.
    /// </summary>
    private int NextChoice()
    {
        var chosen = ChosenSeconds();

        if (IsStarted || Seconds != chosen)
            return chosen;

        var durations = Durations();

        return durations.FirstOrDefault(x => x > chosen) is var next && next > 0
            ? next
            : durations[0];
    }

    /// <summary>
    /// The times the definition's custom params list ("30,60,120"), whatever is no whole number
    /// above 0 left out; with none, the hotel's default time alone.
    /// </summary>
    private int[] Durations() =>
        _durations ??= (_ctx.Definition.CustomParams ?? string.Empty)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(x =>
                int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : 0
            )
            .Where(x => x > 0)
            .Distinct()
            .Order()
            .ToArray()
            is { Length: > 0 } listed
            ? listed
            : [RoomConfig.GameDefaultDurationSeconds];
}
