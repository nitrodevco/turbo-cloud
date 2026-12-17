using FluentAssertions;
using Turbo.Primitives.Competition;
using Xunit;

namespace Turbo.Tests.Hotel;

/// <summary>What a reception's <c>date,code;...</c> schedule shows now, and has left to show.</summary>
public sealed class ReceptionScheduleTests
{
    private static readonly DateTimeOffset NOW = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("", "", "", "")]
    [InlineData("2026-12-02 10:00,next", "", "next", "2026-12-02 10:00,next")]
    [InlineData(
        "2026-11-01 10:00,over;2026-11-20 10:00,now;2026-12-10 10:00,next",
        "now",
        "now,next",
        "2026-11-20 10:00,now;2026-12-10 10:00,next"
    )]
    // Written in any order, and from the minute it starts.
    [InlineData(
        "2026-12-10 10:00,next;2026-12-01 12:00,now;2026-11-01 10:00,over",
        "now",
        "next,now",
        "2026-12-10 10:00,next;2026-12-01 12:00,now"
    )]
    // Of two at one time the later written shows.
    [InlineData("2026-11-01 10:00,a;2026-11-01 10:00,b", "b", "b", "2026-11-01 10:00,b")]
    // An entry with no code ends the one before it: nothing shows.
    [InlineData("2026-11-01 10:00,over;2026-11-20 10:00,", "", "", "2026-11-20 10:00,")]
    // One coming back later is still to show.
    [InlineData(
        "2026-11-01 10:00,a;2026-11-20 10:00,b;2026-12-20 10:00,a",
        "b",
        "b,a",
        "2026-11-20 10:00,b;2026-12-20 10:00,a"
    )]
    [InlineData("image,picture.png;whenever,x", "", "", "")]
    public void A_schedule_shows_the_last_started_and_has_the_rest_to_come(
        string schedule,
        string current,
        string codes,
        string withoutPast
    )
    {
        ReceptionSchedule.GetCurrentCode(schedule, NOW).Should().Be(current);
        string.Join(',', ReceptionSchedule.GetCodesFrom(schedule, NOW)).Should().Be(codes);
        ReceptionSchedule.WithoutPast(schedule, NOW).Should().Be(withoutPast);
        ReceptionSchedule.GetCurrentCode(withoutPast, NOW).Should().Be(current);
    }
}
