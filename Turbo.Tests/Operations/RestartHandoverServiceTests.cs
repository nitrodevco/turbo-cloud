using System.Globalization;
using FluentAssertions;
using Microsoft.Extensions.Hosting;
using Turbo.Operations;
using Turbo.Operations.Configuration;
using Turbo.Operations.Updates;
using Turbo.Primitives.Availability;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Texts;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Operations;

/// <summary>
/// A deploy script asking the running hotel to restart, through the files it and the script leave each other, over
/// the real availability service: players get the countdown, the script gets to know how it stands.
/// </summary>
public sealed class RestartHandoverServiceTests : IDisposable
{
    private static readonly DateTime START = new(2026, 12, 1, 5, 0, 0, DateTimeKind.Utc);

    private readonly string _folder = Directory.CreateTempSubdirectory("turbo-updates").FullName;
    private readonly Fakes _fakes = new();
    private readonly ManualTimeProvider _clock = new(START);
    private readonly HotelAvailabilityService _availability;
    private readonly RestartHandoverService _service;
    private List<PlayerId> _online = [new(20)];

    public RestartHandoverServiceTests()
    {
        var operations = new TestOptionsMonitor<OperationsConfig>(new OperationsConfig());

        _fakes.Handlers["GetOnlinePlayerIds"] = _ => (IReadOnlyCollection<PlayerId>)_online;
        _availability = new HotelAvailabilityService(
            operations,
            _clock,
            _fakes.Create<ISessionGateway>(),
            _fakes.Create<Orleans.IGrainFactory>(),
            _fakes.Create<IHotelTextProvider>(),
            _fakes.Create<IHostApplicationLifetime>(),
            new CapturingLogger<IHotelAvailability>()
        );
        _service = new RestartHandoverService(
            new TestOptionsMonitor<UpdatesConfig>(new UpdatesConfig { Directory = _folder }),
            operations,
            _availability,
            _fakes.Create<ISessionGateway>(),
            _fakes.Create<IHotelTextProvider>(),
            _clock,
            new CapturingLogger<RestartHandoverService>()
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Answer => File.ReadAllText(Path.Combine(_folder, "restart.answer")).Trim();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task An_update_restarts_the_hotel_after_a_countdown_players_are_told_the_reason_of()
    {
        await AskAsync("7 update auto");

        _availability.Current.Restart.Should().BeTrue();
        _availability.Current.AtUtc.Should().Be(START.AddMinutes(5));
        _availability.Current.Reason.Should().Contain("update");
        Answer.Should().Be($"7 counting {Unix(START.AddMinutes(5))}");

        // It is asked once, however long the script's file stays there.
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _service.TickAsync(Ct);

        _availability.Current.AtUtc.Should().Be(START.AddMinutes(5));
    }

    [Fact]
    public async Task With_nobody_online_it_restarts_at_once()
    {
        _online = [];

        await AskAsync("7 update auto");
        await _availability.TickAsync(Ct);

        _fakes.Log.Of("StopApplication").Should().ContainSingle();
        _availability.ExitCode.Should().Be(75);
    }

    [Fact]
    public async Task A_restart_called_off_is_told_to_the_script()
    {
        await AskAsync("7 update auto");

        _availability.Cancel();
        await _service.TickAsync(Ct);

        Answer.Should().Be("7 called-off");

        // And stays so: the file being there still is not another request.
        await _service.TickAsync(Ct);

        _availability.Current.Should().Be(HotelAvailabilitySnapshot.Open);
    }

    [Fact]
    public async Task A_restart_staff_had_counting_down_already_takes_the_update_with_it()
    {
        _availability.ScheduleRestart(TimeSpan.FromMinutes(2), "New settings");

        await AskAsync("7 update auto");

        _availability.Current.Reason.Should().Be("New settings");
        Answer.Should().Be($"7 counting {Unix(START.AddMinutes(2))}");

        // Staff change their mind about when: still a restart.
        _availability.ScheduleRestart(TimeSpan.FromMinutes(10), "Later");
        await _service.TickAsync(Ct);

        Answer.Should().Be($"7 counting {Unix(START.AddMinutes(10))}");

        // It was theirs, so a script that gives up leaves it be.
        await WithdrawAsync();

        _availability.Current.Restart.Should().BeTrue();
    }

    [Fact]
    public async Task A_script_that_gives_up_takes_its_countdown_with_it()
    {
        await AskAsync("7 update auto");
        await WithdrawAsync();

        _availability.Current.Should().Be(HotelAvailabilitySnapshot.Open);
        File.Exists(Path.Combine(_folder, "restart.answer")).Should().BeFalse();
    }

    [Fact]
    public async Task A_hotel_closed_on_purpose_is_not_opened_by_an_update()
    {
        _availability.ScheduleMaintenance(TimeSpan.Zero, "Maintenance");
        await _availability.TickAsync(Ct);

        await AskAsync("7 update auto");

        Answer.Should().Be("7 refused the hotel is in maintenance");
        _availability.Current.Phase.Should().Be(HotelAvailabilityPhase.Maintenance);

        // Somebody who asks for it themselves knows that it does.
        await AskAsync("8 update asked");

        Answer.Should().StartWith("8 counting ");
        _availability.Current.Restart.Should().BeTrue();
    }

    [Fact]
    public async Task A_shutdown_is_overruled_by_nobody()
    {
        _availability.ScheduleShutdown(TimeSpan.FromMinutes(5), string.Empty);

        await AskAsync("7 restart asked");

        Answer.Should().Be("7 refused a shutdown is counting down");
        _availability.Current.Restart.Should().BeFalse();
    }

    private async Task AskAsync(string request)
    {
        await File.WriteAllTextAsync(Path.Combine(_folder, "restart"), request + "\n", Ct);
        await _service.TickAsync(Ct);
    }

    private async Task WithdrawAsync()
    {
        File.Delete(Path.Combine(_folder, "restart"));
        await _service.TickAsync(Ct);
    }

    private static string Unix(DateTime at) =>
        new DateTimeOffset(at, TimeSpan.Zero)
            .ToUnixTimeSeconds()
            .ToString(CultureInfo.InvariantCulture);
}
