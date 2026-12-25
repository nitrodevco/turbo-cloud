namespace Turbo.Main.Startup;

/// <summary>
/// What <c>Turbo.Main setup</c> was asked, and what is left over for the host's configuration. A
/// null <see cref="Data"/> is asked for. <see cref="HotelFile"/> is where the hotel is, for its
/// database (<see cref="SetupHotelFile"/>), and <see cref="OnlyAddresses"/> says that nothing but its
/// addresses was asked for.
/// </summary>
internal sealed record SetupCommandOptions(
    string? Data,
    string? HotelFile,
    bool OnlyAddresses,
    SetupOwnerLink OwnerLink,
    bool Help,
    string? Error,
    string[] HostArgs
);
