namespace Turbo.Gamedata.ClientReleases.Imager;

/// <summary>An imager that is kept: its folder among the imagers, and the commit it was built from.</summary>
internal sealed record ImagerBuild(string Build, string Commit);
