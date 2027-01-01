using Turbo.Primitives.Settings;

namespace Turbo.Operations.Configuration;

/// <summary>Updating the hotel: the files the server and its updater leave each other, and the warning players get.</summary>
public sealed class UpdatesConfig
{
    public const string SECTION_NAME = "Turbo:Updates";

    /// <summary>
    /// The folder the server and its updater leave each other files in, which the deploy scripts set
    /// (<c>scripts/ploi/lib.sh</c>). Empty for a server they didn't start: it is not updated from the panel, and
    /// whatever restarts it gives no warning.
    /// </summary>
    [StartupSetting]
    public string Directory { get; init; } = "";

    /// <summary>
    /// How many minutes players are warned before the hotel restarts for an update, or for
    /// <c>sudo turbo restart</c>; 0 for no warning. With nobody online it restarts at once.
    /// </summary>
    [LiveSetting]
    public int CountdownMinutes { get; init; } = 5;

    /// <summary>How much of the end of an update's log the panel shows, in kilobytes.</summary>
    [LiveSetting]
    public int LogKilobytes { get; init; } = 64;
}
