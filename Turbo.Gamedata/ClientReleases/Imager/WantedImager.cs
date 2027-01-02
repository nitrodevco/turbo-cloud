using System.Collections.Generic;

namespace Turbo.Gamedata.ClientReleases.Imager;

/// <summary>
/// <c>wanted.json</c>, what the imager's service is asked to run.
/// </summary>
/// <param name="Request">Another each time, so that the same build can be asked for again.</param>
/// <param name="Build">The build's folder.</param>
/// <param name="Commit">What it was built from.</param>
/// <param name="Settings">What it is started with (<see cref="ImagerSettings"/>); null in one an older server wrote.</param>
/// <param name="Run">Whether it is to run. Off, the build is only kept, for when it is turned on.</param>
internal sealed record WantedImager(
    string Request,
    string Build,
    string Commit,
    IReadOnlyDictionary<string, string>? Settings,
    bool Run = true
);
