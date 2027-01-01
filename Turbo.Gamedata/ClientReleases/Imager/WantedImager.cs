namespace Turbo.Gamedata.ClientReleases.Imager;

/// <summary>
/// <c>wanted.json</c>, what the imager's service is asked to run.
/// </summary>
/// <param name="Request">Another each time, so that the same build can be asked for again.</param>
/// <param name="Build">The build's folder.</param>
/// <param name="Commit">What it was built from.</param>
/// <param name="Hotel">Where the service finds the hotel's web host, for the imager's settings.</param>
internal sealed record WantedImager(string Request, string Build, string Commit, string Hotel);
