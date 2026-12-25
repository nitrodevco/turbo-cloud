using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The games, teams and time boxes as Habbo's editors save them: every value each editor can send
/// (the sliders, radios and checkboxes of the WIN63-202610201032 editors) is kept, and the timers
/// count in Habbo's units. What a never-saved box opens with is in
/// <see cref="WiredOfficialEditorContractTests"/>. Case ids are category.code.case, e.g.
/// action.6.E9: the box by its wired code, then the case (E editor).
/// </summary>
public sealed class WiredGamesTimeEditorTests
{
    private const int BOX = 2;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, Type, string, int, int[]> EditorValues =>
        new()
        {
            // case, box, class, param index, every boundary or choice the official editor can save
            // (the other params keep the fresh box's defaults)
            {
                "action.6.E9",
                typeof(WiredActionGiveScore),
                "wf_act_give_score",
                0,
                [-1000, -1, 1, 1000]
            },
            { "action.6.E10", typeof(WiredActionGiveScore), "wf_act_give_score", 1, [0, 1, 10] },
            {
                "action.14.E9",
                typeof(WiredActionGiveScoreToTeam),
                "wf_act_give_score_tm",
                0,
                [-1000, -1, 1, 1000]
            },
            {
                "action.14.E10",
                typeof(WiredActionGiveScoreToTeam),
                "wf_act_give_score_tm",
                1,
                [0, 1, 10]
            },
            {
                "action.14.E11",
                typeof(WiredActionGiveScoreToTeam),
                "wf_act_give_score_tm",
                2,
                [1, 2, 3, 4]
            },
            { "action.9.E9", typeof(WiredActionJoinTeam), "wf_act_join_team", 0, [1, 2, 3, 4] },
            { "action.9.E10", typeof(WiredActionJoinTeam), "wf_act_join_team", 1, [0, 1, 2] },
            {
                "action.28.E9",
                typeof(WiredActionControlClock),
                "wf_act_control_clock",
                0,
                [0, 1, 2, 3, 4]
            },
            { "action.38.E11", typeof(WiredActionAdjustClock), "wf_act_adjust_clock", 2, [0, 1] },
            {
                "action.38.E12",
                typeof(WiredActionAdjustClock),
                "wf_act_adjust_clock",
                3,
                [0, 1, 2]
            },
            {
                "condition.24.E9",
                typeof(WiredConditionDateRangeActive),
                "wf_cnd_date_rng_active",
                0,
                [0, 1_798_761_600, int.MaxValue]
            },
            {
                "condition.24.E10",
                typeof(WiredConditionDateRangeActive),
                "wf_cnd_date_rng_active",
                1,
                [0, 1_798_761_600, int.MaxValue]
            },
            {
                "condition.28.E9",
                typeof(WiredConditionTimeMatches),
                "wf_cnd_match_time",
                0,
                [0, 1]
            },
            {
                "condition.28.E10",
                typeof(WiredConditionTimeMatches),
                "wf_cnd_match_time",
                1,
                [0, 1]
            },
            {
                "condition.28.E11",
                typeof(WiredConditionTimeMatches),
                "wf_cnd_match_time",
                2,
                [0, 1]
            },
            {
                "condition.28.E12",
                typeof(WiredConditionTimeMatches),
                "wf_cnd_match_time",
                3,
                [0, 59]
            },
            {
                "condition.28.E13",
                typeof(WiredConditionTimeMatches),
                "wf_cnd_match_time",
                4,
                [0, 59]
            },
            {
                "condition.28.E14",
                typeof(WiredConditionTimeMatches),
                "wf_cnd_match_time",
                5,
                [0, 59]
            },
            {
                "condition.28.E15",
                typeof(WiredConditionTimeMatches),
                "wf_cnd_match_time",
                6,
                [0, 59]
            },
            {
                "condition.28.E16",
                typeof(WiredConditionTimeMatches),
                "wf_cnd_match_time",
                7,
                [0, 23]
            },
            {
                "condition.28.E17",
                typeof(WiredConditionTimeMatches),
                "wf_cnd_match_time",
                8,
                [0, 23]
            },
            {
                "condition.29.E9",
                typeof(WiredConditionDateMatches),
                "wf_cnd_match_date",
                0,
                [0, 1]
            },
            {
                "condition.29.E10",
                typeof(WiredConditionDateMatches),
                "wf_cnd_match_date",
                1,
                [0, 1]
            },
            {
                "condition.29.E11",
                typeof(WiredConditionDateMatches),
                "wf_cnd_match_date",
                2,
                [0, 1, 64, 127]
            },
            {
                "condition.29.E12",
                typeof(WiredConditionDateMatches),
                "wf_cnd_match_date",
                3,
                [1, 31]
            },
            {
                "condition.29.E13",
                typeof(WiredConditionDateMatches),
                "wf_cnd_match_date",
                4,
                [1, 31]
            },
            {
                "condition.29.E14",
                typeof(WiredConditionDateMatches),
                "wf_cnd_match_date",
                5,
                [0, 1, 2048, 4095]
            },
            {
                "condition.29.E15",
                typeof(WiredConditionDateMatches),
                "wf_cnd_match_date",
                6,
                [0, 9999]
            },
            {
                "condition.29.E16",
                typeof(WiredConditionDateMatches),
                "wf_cnd_match_date",
                7,
                [0, 9999]
            },
            {
                "condition.3.E9",
                typeof(WiredConditionTimerMoreThan),
                "wf_cnd_time_more_than",
                0,
                [2, 1201]
            },
            {
                "condition.4.E9",
                typeof(WiredConditionTimerLessThan),
                "wf_cnd_time_less_than",
                0,
                [2, 1201]
            },
            {
                "condition.31.E9",
                typeof(WiredConditionTeamHasRank),
                "wf_cnd_team_has_rank",
                0,
                [0, 1, 2, 3, 4]
            },
            {
                "condition.31.E10",
                typeof(WiredConditionTeamHasRank),
                "wf_cnd_team_has_rank",
                1,
                [0, 1, 2, 3]
            },
            {
                "condition.34.E9",
                typeof(WiredConditionTeamHasScore),
                "wf_cnd_team_has_score",
                0,
                [0, 1, 2, 3, 4]
            },
            {
                "condition.34.E11",
                typeof(WiredConditionTeamHasScore),
                "wf_cnd_team_has_score",
                2,
                [0, 1, 2]
            },
            {
                "condition.35.E11",
                typeof(WiredConditionCounterTimeMatch),
                "wf_cnd_counter_time_matches",
                2,
                [0, 1]
            },
            {
                "condition.35.E12",
                typeof(WiredConditionCounterTimeMatch),
                "wf_cnd_counter_time_matches",
                3,
                [0, 1, 2]
            },
            {
                "condition.6.E9",
                typeof(WiredConditionHabboInTeam),
                "wf_cnd_actor_in_team",
                0,
                [0, 1, 2, 3, 4]
            },
            {
                "trigger.10.E9",
                typeof(WiredTriggerScoreAchieved),
                "wf_trg_score_achieved",
                0,
                [1, 1000]
            },
            {
                "trigger.10.E10",
                typeof(WiredTriggerScoreAchieved),
                "wf_trg_score_achieved",
                1,
                [0, 1, 2, 3, 4]
            },
            {
                "trigger.12.E9",
                typeof(WiredTriggerLongPeriodically),
                "wf_trg_period_long",
                0,
                [1, 120]
            },
            {
                "trigger.15.E9",
                typeof(WiredTriggerCounterReachesTime),
                "wf_trg_clock_counter",
                0,
                [0, 59]
            },
            {
                "trigger.15.E11",
                typeof(WiredTriggerCounterReachesTime),
                "wf_trg_clock_counter",
                2,
                [0, 1]
            },
            {
                "trigger.19.E9",
                typeof(WiredTriggerShortPeriodically),
                "wf_trg_period_short",
                0,
                [1, 10]
            },
            { "trigger.3.E9", typeof(WiredTriggerAtTime), "wf_trg_at_given_time", 0, [1, 1200] },
            {
                "trigger.6.E9",
                typeof(WiredTriggerPeriodically),
                "wf_trg_periodically",
                0,
                [1, 120]
            },
        };

    [Theory]
    [MemberData(nameof(EditorValues))]
    public async Task Every_value_the_official_editor_saves_is_kept(
        string caseId,
        Type logic,
        string name,
        int index,
        int[] values
    )
    {
        var box = Add(logic, name);
        await box.LoadWiredAsync(Ct);
        var defaults = box.GetSnapshot().DefaultIntParams.ToArray();

        foreach (var value in values)
        {
            var ints = defaults.ToArray();
            ints[index] = value;

            (await SaveAsync(box, ints)).Should().BeTrue($"{caseId} saves {value}");
            box.GetSnapshot().IntParams.Should().Equal(ints, caseId);
        }
    }

    /// <summary>
    /// trigger.6/12/19.E9, trigger.3.E9: Periodically counts half-second pulses, the long one five
    /// seconds a unit, the short one 50 ms a unit; "at given time" two pulses a second.
    /// </summary>
    [Theory]
    [InlineData("trigger.6.E9", typeof(WiredTriggerPeriodically), "wf_trg_periodically", 1, 500)]
    [InlineData(
        "trigger.6.E9",
        typeof(WiredTriggerPeriodically),
        "wf_trg_periodically",
        120,
        60_000
    )]
    [InlineData(
        "trigger.12.E9",
        typeof(WiredTriggerLongPeriodically),
        "wf_trg_period_long",
        1,
        5_000
    )]
    [InlineData(
        "trigger.12.E9",
        typeof(WiredTriggerLongPeriodically),
        "wf_trg_period_long",
        120,
        600_000
    )]
    [InlineData(
        "trigger.19.E9",
        typeof(WiredTriggerShortPeriodically),
        "wf_trg_period_short",
        1,
        50
    )]
    [InlineData(
        "trigger.19.E9",
        typeof(WiredTriggerShortPeriodically),
        "wf_trg_period_short",
        10,
        500
    )]
    public async Task A_periodic_timer_counts_in_its_official_unit(
        string caseId,
        Type logic,
        string name,
        int units,
        int periodMs
    )
    {
        var box = (WiredTriggerPeriodically)Add(logic, name);

        (await SaveAsync(box, [units])).Should().BeTrue(caseId);
        // The saved stack is rebuilt before the timers next run, which loads the box again.
        await box.LoadWiredAsync(Ct);

        box.GetPeriodicDelayMs().Should().Be(periodMs, caseId);
    }

    /// <summary>
    /// trigger.6/12/19.B2, trigger.3.B2 (official client capture 2026-10-25, wlab13, read back
    /// with Open): past the editor's range the plain and long repeaters keep 121 and store 0 as 1,
    /// the short one clamps to 1..10, "at given time" keeps 0 and 1201. The plain one at 121 ran
    /// every 60.5 s (6/6). Ours refused all but the short one's.
    /// </summary>
    [Theory]
    [InlineData("trigger.6.B2", typeof(WiredTriggerPeriodically), "wf_trg_periodically", 0, 1)]
    [InlineData("trigger.6.B2", typeof(WiredTriggerPeriodically), "wf_trg_periodically", 121, 121)]
    [InlineData("trigger.12.B2", typeof(WiredTriggerLongPeriodically), "wf_trg_period_long", 0, 1)]
    [InlineData(
        "trigger.12.B2",
        typeof(WiredTriggerLongPeriodically),
        "wf_trg_period_long",
        121,
        121
    )]
    [InlineData(
        "trigger.19.B2",
        typeof(WiredTriggerShortPeriodically),
        "wf_trg_period_short",
        0,
        1
    )]
    [InlineData(
        "trigger.19.B2",
        typeof(WiredTriggerShortPeriodically),
        "wf_trg_period_short",
        11,
        10
    )]
    [InlineData("trigger.3.B2", typeof(WiredTriggerAtTime), "wf_trg_at_given_time", 0, 0)]
    [InlineData("trigger.3.B2", typeof(WiredTriggerAtTime), "wf_trg_at_given_time", 1201, 1201)]
    public async Task A_timer_past_the_editors_range_is_stored_as_Habbo_stores_it(
        string caseId,
        Type logic,
        string name,
        int sent,
        int stored
    )
    {
        var box = Add(logic, name);

        (await SaveAsync(box, [sent])).Should().BeTrue($"{caseId} saves {sent}");
        box.GetSnapshot().IntParams.Should().Equal([stored], caseId);
    }

    [Fact]
    public async Task Periodically_at_121_pulses_runs_every_60_5_seconds_trigger_6_B2()
    {
        var box = (WiredTriggerPeriodically)Add(
            typeof(WiredTriggerPeriodically),
            "wf_trg_periodically"
        );

        (await SaveAsync(box, [121])).Should().BeTrue();
        await box.LoadWiredAsync(Ct);

        box.GetPeriodicDelayMs().Should().Be(60_500);
    }

    [Theory]
    [InlineData(1, 500)]
    [InlineData(1200, 600_000)]
    public async Task At_given_time_counts_half_second_pulses_trigger_3_E9(int pulses, long atMs)
    {
        var box = _room.AddBox<WiredTriggerAtTime>(BOX, 0, 0, "wf_trg_at_given_time");

        (await SaveAsync(box, [pulses])).Should().BeTrue();

        box.GetTargetMs().Should().Be(atMs);
    }

    /// <summary>
    /// trigger.15.E9/E11: the clock trigger's seconds (0 to 59), minutes and half second add up
    /// to the half seconds the counter is compared in.
    /// </summary>
    [Fact]
    public async Task The_clock_trigger_reaches_its_time_in_half_seconds_trigger_15_E9_E11()
    {
        var box = _room.AddBox<WiredTriggerCounterReachesTime>(BOX, 0, 0, "wf_trg_clock_counter");

        (await SaveAsync(box, [59, 99, 1])).Should().BeTrue();

        box.GetTargetHalfSeconds().Should().Be(((99 * 60) + 59) * 2 + 1);
    }

    /// <summary>Each save of a counter box (the trigger takes the first three ints) and what was held.</summary>
    public static TheoryData<Type, string, int[], int[]> CounterTimesOutOfRange
    {
        get
        {
            var data = new TheoryData<Type, string, int[], int[]>();
            (int[] Saved, int[] Held)[] times =
            [
                ([0, 100, 0, 1], [0, 99, 0, 1]),
                ([0, 500, 0, 1], [0, 99, 0, 1]),
                ([0, -1, 0, 1], [0, 0, 0, 1]),
                ([60, 10, 0, 1], [59, 10, 0, 1]),
                ([-1, 11, 0, 1], [0, 11, 0, 1]),
                ([7, 11, 2, 1], [7, 11, 1, 1]),
                ([7, 11, -1, 1], [7, 11, 0, 1]),
            ];
            (int[] Saved, int[] Held)[] kinds =
            [
                ([7, 11, 0, 9], [7, 11, 0, 0]),
                ([7, 11, 0, -1], [7, 11, 0, 0]),
            ];

            foreach (var (saved, held) in times)
                data.Add(
                    typeof(WiredTriggerCounterReachesTime),
                    "wf_trg_clock_counter",
                    saved[..3],
                    held[..3]
                );

            foreach (var (saved, held) in times.Concat(kinds))
            {
                data.Add(typeof(WiredActionAdjustClock), "wf_act_adjust_clock", saved, held);
                data.Add(
                    typeof(WiredConditionCounterTimeMatch),
                    "wf_cnd_counter_time_matches",
                    saved,
                    held
                );
            }

            return data;
        }
    }

    /// <summary>
    /// The three counter boxes pull a time out of range in, each part on its own, and store a type
    /// or comparison they do not know as the first; none refuses the save (official client capture
    /// 2026-12-24, read back with Open after every save). The trigger and the effect refused all
    /// of these.
    /// </summary>
    [Theory]
    [MemberData(nameof(CounterTimesOutOfRange))]
    public async Task A_counter_box_pulls_in_what_is_out_of_range(
        Type logic,
        string name,
        int[] saved,
        int[] held
    )
    {
        var box = Add(logic, name);

        (await SaveAsync(box, saved)).Should().BeTrue(name);
        box.GetSnapshot().IntParams.Should().Equal(held, name);
    }

    /// <summary>
    /// The time zones Habbo offers the time and date conditions (<c>wired.timezones</c> in the
    /// official external variables, 2026-10-12): each one is read in that zone, not in the room's
    /// fallback. condition.28.E18 / condition.29.E17.
    /// </summary>
    public static TheoryData<string> OfficialTimezones =>
        new(
            "Europe/London",
            "America/Antigua",
            "America/Barbados",
            "America/Guyana",
            "America/Jamaica",
            "America/Puerto_Rico",
            "Australia/Adelaide",
            "Australia/Brisbane",
            "Australia/Darwin",
            "Australia/Eucla",
            "Australia/Lord_Howe",
            "Australia/Perth",
            "Australia/Sydney",
            "Canada/Atlantic",
            "Canada/Central",
            "Canada/Eastern",
            "Canada/Mountain",
            "Canada/Newfoundland",
            "Canada/Pacific",
            "Canada/Saskatchewan",
            "Canada/Yukon",
            "Pacific/Auckland",
            "US/Alaska",
            "US/Aleutian",
            "US/Arizona",
            "US/Central",
            "US/East-Indiana",
            "US/Eastern",
            "US/Hawaii",
            "US/Indiana-Starke",
            "US/Michigan",
            "US/Mountain",
            "US/Pacific",
            "US/Samoa"
        );

    /// <summary>
    /// Every old name of the tz database reads as the zone it links to, winter and summer, whether
    /// the host has the old name or not (CI's Ubuntu image and a hotel on Ubuntu 24.04 have not).
    /// condition.28.E18 / condition.29.E17.
    /// </summary>
    [Fact]
    public void An_old_timezone_name_reads_as_the_zone_it_links_to_condition_28_E18()
    {
        var unknown = new List<string>();

        foreach (var (old, target) in WiredTimeZones.LegacyLinks)
        {
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(target, out var zone))
            {
                unknown.Add(target);
                continue;
            }

            foreach (var month in new[] { 1, 7 })
            {
                var at = new DateTimeOffset(2026, month, 15, 12, 0, 0, TimeSpan.Zero);

                WiredTimeZones
                    .Find(old)
                    .GetUtcOffset(at)
                    .Should()
                    .Be(zone.GetUtcOffset(at), $"{old} is {target}");
            }
        }

        // The one zone Windows has not.
        unknown.Should().BeSubsetOf(["Asia/Urumqi"]);
    }

    /// <summary>
    /// What a host without the old names is asked: the name, then the zone it links to. Only the
    /// twenty in Habbo's list were known, so a box lost any other on such a host.
    /// </summary>
    [Theory]
    [InlineData("US/Central", "America/Chicago")]
    [InlineData("Canada/Newfoundland", "America/St_Johns")]
    [InlineData("US/Samoa", "Pacific/Pago_Pago")]
    [InlineData("Asia/Calcutta", "Asia/Kolkata")]
    [InlineData("America/Argentina/ComodRivadavia", "America/Argentina/Catamarca")]
    [InlineData("EST5EDT", "America/New_York")]
    public void A_host_without_the_old_timezone_names_finds_their_zones(string old, string target)
    {
        var asked = new List<string>();

        WiredTimeZones
            .Resolve(old, id =>
            {
                asked.Add(id);

                return id == target ? TimeZoneInfo.Utc : null;
            })
            .Should()
            .BeSameAs(TimeZoneInfo.Utc);
        asked.Should().Equal(old, target);

        WiredTimeZones.Resolve("Mars/Olympus", _ => null).Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(OfficialTimezones))]
    public async Task Time_matches_reads_the_hour_in_each_official_timezone_condition_28_E18(
        string timezone
    )
    {
        var utc = _room.Clock.GetUtcNow();
        var hour = TimeZoneInfo.ConvertTime(utc, WiredTimeZones.Find(timezone)).Hour;
        var condition = _room.AddBox<WiredConditionTimeMatches>(BOX, 0, 0, "wf_cnd_match_time");

        (await SaveAsync(condition, [0, 0, 1, 0, 0, 0, 0, hour, hour], timezone)).Should().BeTrue();
        condition.Evaluate(Context()).Should().BeTrue($"{timezone} reads {hour}h");

        var other = (hour + 12) % 24;
        (await SaveAsync(condition, [0, 0, 1, 0, 0, 0, 0, other, other], timezone))
            .Should()
            .BeTrue();
        condition.Evaluate(Context()).Should().BeFalse($"{timezone} does not read {other}h");
    }

    /// <summary>
    /// qlab-ctx29 c10 to c12 (official client capture 2026-12-21): Time Matches saved with
    /// "Mars/Olympus" opened with no timezone, with "Europe/Helsinki", which Habbo's list does not
    /// offer, kept it, and Date Matches with "Mars/Olympus" opened with none. "EET" is an old name
    /// Windows and Ubuntu 26.04 have not, so it is known through the zone it links to.
    /// </summary>
    [Theory]
    [InlineData("wf_cnd_match_time", "Mars/Olympus", "")]
    [InlineData("wf_cnd_match_time", "Europe/Helsinki", "Europe/Helsinki")]
    [InlineData("wf_cnd_match_time", "EET", "EET")]
    [InlineData("wf_cnd_match_date", "Mars/Olympus", "")]
    [InlineData("wf_cnd_match_date", "EET", "EET")]
    public async Task A_timezone_the_server_does_not_know_is_stored_as_none(
        string name,
        string sent,
        string stored
    )
    {
        var condition =
            name == "wf_cnd_match_time"
                ? (FurnitureWiredLogic)_room.AddBox<WiredConditionTimeMatches>(BOX, 0, 0, name)
                : _room.AddBox<WiredConditionDateMatches>(BOX, 0, 0, name);
        int[] ints =
            name == "wf_cnd_match_time"
                ? [0, 0, 0, 0, 0, 0, 0, 0, 0]
                : [0, 0, 127, 1, 1, 4095, 0, 0];

        (await SaveAsync(condition, ints, sent)).Should().BeTrue();

        condition.GetSnapshot().StringParam.Should().Be(stored);
    }

    /// <summary>
    /// condition.29.B2-B2c (official client capture 2026-10-25 09:36-09:39Z, wlab13): Saturday
    /// 23:3x in US/Hawaii, Sunday the 25th in Europe/London. Weekday and day are read in the box's
    /// zone (11/11); a day range with min past max wraps over the month end (5/5); a year range
    /// with min past max never holds (5/5). Ours swapped both ranges.
    /// </summary>
    [Theory]
    [InlineData("condition.29.B2", "Europe/London", 64, 0, 0, 0, 0, true)]
    [InlineData("condition.29.B2", "US/Hawaii", 64, 0, 0, 0, 0, false)]
    [InlineData("condition.29.B2", "US/Hawaii", 32, 0, 0, 0, 0, true)]
    [InlineData("condition.29.B2", "Europe/London", 32, 0, 0, 0, 0, false)]
    [InlineData("condition.29.B2", "US/Hawaii", 127, 24, 24, 0, 0, true)]
    [InlineData("condition.29.B2", "US/Hawaii", 127, 25, 25, 0, 0, false)]
    [InlineData("condition.29.B2", "Europe/London", 127, 25, 25, 0, 0, true)]
    [InlineData("condition.29.B2b", "Europe/London", 127, 30, 26, 0, 0, true)]
    [InlineData("condition.29.B2b", "Europe/London", 127, 27, 25, 0, 0, true)]
    [InlineData("condition.29.B2b", "Europe/London", 127, 26, 24, 0, 0, false)]
    [InlineData("condition.29.B2c", "Europe/London", 127, 0, 0, 2026, 2026, true)]
    [InlineData("condition.29.B2c", "Europe/London", 127, 0, 0, 2027, 2025, false)]
    [InlineData("condition.29.B2c", "Europe/London", 127, 0, 0, 2025, 2025, false)]
    [InlineData("condition.29.B2c", "Europe/London", 127, 0, 0, 2027, 2030, false)]
    public async Task Date_matches_reads_its_own_zone_and_wraps_only_the_day_range(
        string caseId,
        string timezone,
        int weekdays,
        int dayMin,
        int dayMax,
        int yearMin,
        int yearMax,
        bool holds
    )
    {
        var room = new WiredRoom(
            8,
            8,
            clock: new ManualTimeProvider(new DateTimeOffset(2026, 10, 25, 9, 37, 0, TimeSpan.Zero))
        );
        var condition = room.AddBox<WiredConditionDateMatches>(BOX, 0, 0, "wf_cnd_match_date");
        var useDay = dayMin > 0 ? 1 : 0;
        var useYear = yearMin > 0 ? 1 : 0;

        (
            await room.SaveAsync<UpdateConditionMessage>(
                BOX,
                intParams:
                [
                    useDay,
                    useYear,
                    weekdays,
                    Math.Max(dayMin, 1),
                    Math.Max(dayMax, 1),
                    4095,
                    yearMin,
                    yearMax,
                ],
                stringParam: timezone,
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue(caseId);

        condition.Evaluate(Context(room)).Should().Be(holds, caseId);
    }

    private FurnitureWiredLogic Add(Type logic, string name) =>
        (FurnitureWiredLogic)
            typeof(WiredRoom)
                .GetMethod(nameof(WiredRoom.AddBox))!
                .MakeGenericMethod(logic)
                .Invoke(_room, [BOX, 0, 0, name])!;

    private Task<bool> SaveAsync(FurnitureWiredLogic box, int[] ints, string text = "") =>
        box switch
        {
            FurnitureWiredTriggerLogic => _room.SaveAsync<UpdateTriggerMessage>(
                BOX,
                intParams: ints,
                stringParam: text
            ),
            FurnitureWiredConditionLogic => _room.SaveAsync<UpdateConditionMessage>(
                BOX,
                intParams: ints,
                stringParam: text,
                definitionSpecifics: [0]
            ),
            _ => _room.SaveAsync<UpdateActionMessage>(
                BOX,
                intParams: ints,
                stringParam: text,
                definitionSpecifics: [0]
            ),
        };

    private WiredProcessingContext Context() => Context(_room);

    private static WiredProcessingContext Context(WiredRoom room) =>
        new(room.Harness.Room)
        {
            Event = new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [],
            },
            Stack = room.Harness.Fakes.Create<IWiredStack>(),
        };
}
